using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace NetGuard.Service
{
    /// <summary>
    /// Core agent: owns state, firewall engine and all listeners.
    /// </summary>
    public sealed class Agent : IDisposable
    {
        private readonly object _sync = new object();
        private readonly ServiceConfig _config;
        private readonly string _dataDir;
        private readonly string _statePath;
        private readonly bool _dryRun;
        private readonly Logger _log;
        private readonly FirewallEngine _firewall;
        private readonly List<IDisposable> _listeners = new List<IDisposable>();

        private PersistedState _state;
        private Timer _timer;
        private int _ticks;
        private DateTime _lastThrottledLog = DateTime.MinValue;

        public Agent(ServiceConfig config, string dataDir, bool dryRun)
        {
            _config = config;
            _dataDir = dataDir;
            _dryRun = dryRun;
            _statePath = Path.Combine(dataDir, "state.json");

            string logDirectory = Path.Combine(dataDir, "logs");
            Directory.CreateDirectory(logDirectory);

            _log = new Logger(Path.Combine(logDirectory, "netguard.log"));
            _state = PersistedState.Load(_statePath);
            _firewall = new FirewallEngine(config, _log, dryRun);
        }

        public Logger Log
        {
            get { return _log; }
        }

        public static Agent CreateDefault(bool dryRun)
        {
            string dataDir = @"C:\ProgramData\NetGuard";
            Directory.CreateDirectory(dataDir);

            string configPath = Path.Combine(dataDir, "config.json");
            if (!File.Exists(configPath))
            {
                throw new FileNotFoundException("NetGuard configuration not found: " + configPath);
            }

            ServiceConfig config = ServiceConfig.Load(configPath);
            if (string.IsNullOrEmpty(config.Token))
            {
                throw new InvalidOperationException("NetGuard token is not configured: " + configPath);
            }

            return new Agent(config, dataDir, dryRun);
        }

        public void Start(bool echo)
        {
            _log.Echo = echo;
            _log.Info("NetGuard " + Protocol.Version + " starting (dryRun=" + _dryRun + ")");

            lock (_sync)
            {
                if (_state.Blocked)
                {
                    try
                    {
                        ApplyResult result = _firewall.ApplyBlock();
                        if (result.Ok)
                        {
                            _log.Info("Blocking rules re-applied after service start");
                        }
                        else
                        {
                            _log.Error("Could not re-apply blocking rules: " + result.Message);
                        }
                    }
                    catch (Exception exception)
                    {
                        _log.Error("Could not re-apply blocking rules: " + exception.Message);
                    }
                }
            }

            if (_config.EnableTcp)
            {
                var tcp = new TcpServer(this, _log, _config.ControlPort);
                tcp.Start();
                _listeners.Add(tcp);
            }

            var pipe = new PipeServer(this, _log);
            pipe.Start();
            _listeners.Add(pipe);

            var discovery = new DiscoveryResponder(this, _log, _config.DiscoveryPort);
            discovery.Start();
            _listeners.Add(discovery);

            _timer = new Timer(OnTimer, null, 5000, 5000);

            _log.Info("Control endpoints started: pipe=\"" + Protocol.PipeName + "\", tcp=" + _config.ControlPort +
                      ", discovery=" + _config.DiscoveryPort);

            if (_state.Blocked)
            {
                EnsureRules();
            }
        }

        public void Dispose()
        {
            if (_timer != null)
            {
                _timer.Dispose();
                _timer = null;
            }

            foreach (IDisposable listener in _listeners)
            {
                try
                {
                    listener.Dispose();
                }
                catch
                {
                    // ignore
                }
            }

            _listeners.Clear();
            _log.Info("NetGuard stopped");
        }

        public string GetStatusWire()
        {
            return GetStatus().ToWire();
        }

        public void HandleClient(Stream stream, string remote, bool tcp)
        {
            try
            {
                string line = LineIo.ReadLine(stream, 8000);
                if (line == null)
                {
                    return;
                }

                string command = line.Trim();
                if (command.Length == 0)
                {
                    return;
                }

                string verb = Protocol.FirstToken(command).ToUpperInvariant();
                bool requiresAuth = verb == Protocol.CmdUnblock ||
                                    (tcp && verb == Protocol.CmdBlock);

                if (requiresAuth)
                {
                    string nonce = Auth.NewNonce();
                    LineIo.WriteLine(stream, Protocol.ChallengePrefix + nonce);

                    string authLine = LineIo.ReadLine(stream, 8000);
                    if (!VerifyAuth(command, nonce, authLine))
                    {
                        _log.Warn("Authentication failed from " + remote + " for " + verb);
                        LineIo.WriteLine(stream, "ERR bad-token authentication failed");
                        return;
                    }
                }

                string response = Dispatch(command, remote);
                LineIo.WriteLine(stream, response);
            }
            catch (Exception exception)
            {
                try
                {
                    LineIo.WriteLine(stream, "ERR protocol " + Protocol.OneLine(exception.Message));
                }
                catch
                {
                    // client already gone
                }
            }
        }

        private bool VerifyAuth(string command, string nonce, string authLine)
        {
            if (string.IsNullOrEmpty(authLine) ||
                !authLine.StartsWith(Protocol.AuthPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string provided = authLine.Substring(Protocol.AuthPrefix.Length).Trim();
            string expected = Auth.ComputeHmac(_config.Token, command, nonce);
            return Auth.FixedTimeEquals(expected, provided);
        }

        private string Dispatch(string command, string remote)
        {
            string verb = Protocol.FirstToken(command).ToUpperInvariant();

            switch (verb)
            {
                case Protocol.CmdPing:
                    return "OK pong " + Protocol.Version;

                case Protocol.CmdStatus:
                    return GetStatus().ToWire();

                case Protocol.CmdBlock:
                    return DoBlock(ParseMinutes(Protocol.SecondToken(command)), remote);

                case Protocol.CmdUnblock:
                    return DoUnblock(remote);

                default:
                    return "ERR unknown-command " + verb;
            }
        }

        private static int ParseMinutes(string value)
        {
            int minutes;
            if (!int.TryParse(value, out minutes))
            {
                return 0;
            }

            if (minutes < 0)
            {
                return 0;
            }

            if (minutes > 1440)
            {
                return 1440;
            }

            return minutes;
        }

        private string DoBlock(int minutes, string actor)
        {
            lock (_sync)
            {
                DateTime now = DateTime.Now;

                bool[] enabled;
                try
                {
                    enabled = _firewall.GetFirewallEnabled();
                }
                catch (Exception exception)
                {
                    LogThrottled("Cannot read firewall state: " + exception.Message);
                    return "ERR firewall-unavailable " + Protocol.OneLine(exception.Message);
                }

                bool firewallWasOff = !(enabled[0] && enabled[1] && enabled[2]);
                if (firewallWasOff)
                {
                    _state.FirewallTouched = true;
                    _state.FwDomain = enabled[0];
                    _state.FwPrivate = enabled[1];
                    _state.FwPublic = enabled[2];

                    try
                    {
                        _firewall.EnableAll();
                        _state.Save(_statePath);
                    }
                    catch (Exception exception)
                    {
                        return "ERR firewall-enable " + Protocol.OneLine(exception.Message);
                    }
                }

                ApplyResult applied;
                try
                {
                    applied = _firewall.ApplyBlock();
                }
                catch (Exception exception)
                {
                    return "ERR firewall-apply " + Protocol.OneLine(exception.Message);
                }

                if (!applied.Ok)
                {
                    _log.Error("Cannot apply blocking rules: " + applied.Message);

                    if (firewallWasOff)
                    {
                        try
                        {
                            _firewall.RestoreFirewall(enabled[0], enabled[1], enabled[2]);
                        }
                        catch (Exception restoreException)
                        {
                            _log.Warn("Cannot restore previous firewall state: " + restoreException.Message);
                        }

                        _state.FirewallTouched = false;
                        _state.Save(_statePath);
                    }

                    return "ERR firewall-apply " + Protocol.OneLine(applied.Message);
                }

                if (!_state.Blocked)
                {
                    _state.Since = Protocol.Iso(now);
                }

                _state.Blocked = true;
                _state.Until = minutes > 0 ? Protocol.Iso(now.AddMinutes(minutes)) : null;
                _state.LastActor = actor ?? string.Empty;
                _state.Save(_statePath);

                _log.Info("Internet access blocked by " + actor + " (minutes=" + minutes + ")");
                return GetStatus().ToWire();
            }
        }

        private string DoUnblock(string actor)
        {
            lock (_sync)
            {
                try
                {
                    _firewall.RemoveRules();
                }
                catch (Exception exception)
                {
                    return "ERR firewall-remove " + Protocol.OneLine(exception.Message);
                }

                bool present;
                if (_firewall.TryRulesPresent(out present) && present)
                {
                    _log.Error("Blocking rules are still present after removal");
                    return "ERR firewall-remove Rules are still present";
                }

                if (_state.FirewallTouched)
                {
                    try
                    {
                        _firewall.RestoreFirewall(_state.FwDomain, _state.FwPrivate, _state.FwPublic);
                    }
                    catch (Exception exception)
                    {
                        _log.Warn("Cannot restore previous firewall state: " + exception.Message);
                    }
                }

                _state.Blocked = false;
                _state.Since = null;
                _state.Until = null;
                _state.FirewallTouched = false;
                _state.LastActor = actor ?? string.Empty;
                _state.Save(_statePath);

                _log.Info("Internet access unblocked by " + actor);
                return GetStatus().ToWire();
            }
        }

        private AgentStatus GetStatus()
        {
            lock (_sync)
            {
                var status = new AgentStatus
                {
                    Blocked = _state.Blocked,
                    Since = Protocol.ParseIso(_state.Since),
                    Until = Protocol.ParseIso(_state.Until),
                    Host = Environment.MachineName,
                    DryRun = _dryRun
                };

                try
                {
                    bool[] enabled = _firewall.GetFirewallEnabled();
                    status.FirewallOn = enabled[0] && enabled[1] && enabled[2];
                }
                catch (Exception exception)
                {
                    status.FirewallOn = false;
                    LogThrottled("Cannot read firewall state: " + exception.Message);
                }

                bool present;
                if (_firewall.TryRulesPresent(out present))
                {
                    status.Rules = present ? 2 : 0;

                    if (_state.Blocked && !present)
                    {
                        try
                        {
                            ApplyResult result = _firewall.ApplyBlock();
                            status.Rules = result.Ok ? 2 : 0;
                        }
                        catch
                        {
                            status.Rules = 0;
                        }
                    }
                }
                else
                {
                    status.Rules = -1;
                    LogThrottled("Cannot enumerate firewall rules");
                }

                return status;
            }
        }

        private void OnTimer(object state)
        {
            try
            {
                _ticks++;

                DateTime? until;
                lock (_sync)
                {
                    until = _state.Blocked ? Protocol.ParseIso(_state.Until) : null;
                }

                if (until.HasValue && DateTime.Now >= until.Value)
                {
                    DoUnblock("timer");
                    return;
                }

                if (_ticks % 6 == 0)
                {
                    EnsureRules();
                }
            }
            catch (Exception exception)
            {
                LogThrottled("Timer error: " + exception.Message);
            }
        }

        private void EnsureRules()
        {
            lock (_sync)
            {
                if (!_state.Blocked)
                {
                    return;
                }
            }

            // A student (or a policy) may have turned the firewall off; the
            // blocking rules are useless in that case.
            try
            {
                bool[] enabled = _firewall.GetFirewallEnabled();
                if (!(enabled[0] && enabled[1] && enabled[2]))
                {
                    _log.Warn("Windows Firewall is disabled; enabling it to enforce internet blocking");
                    _firewall.EnableAll();

                    lock (_sync)
                    {
                        _state.FirewallTouched = true;
                        _state.FwDomain = enabled[0];
                        _state.FwPrivate = enabled[1];
                        _state.FwPublic = enabled[2];
                        _state.Save(_statePath);
                    }
                }
            }
            catch (Exception exception)
            {
                LogThrottled("Cannot check firewall state: " + exception.Message);
            }

            bool present;
            if (!_firewall.TryRulesPresent(out present))
            {
                return;
            }

            if (present)
            {
                return;
            }

            _log.Warn("Blocking rules disappeared, re-applying");
            try
            {
                ApplyResult result = _firewall.ApplyBlock();
                if (!result.Ok)
                {
                    _log.Error("Cannot re-apply blocking rules: " + result.Message);
                }
            }
            catch (Exception exception)
            {
                _log.Error("Cannot re-apply blocking rules: " + exception.Message);
            }
        }

        private void LogThrottled(string message)
        {
            DateTime now = DateTime.Now;
            if ((now - _lastThrottledLog).TotalSeconds < 60)
            {
                return;
            }

            _lastThrottledLog = now;
            _log.Warn(message);
        }
    }
}
