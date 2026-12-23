using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace NetGuard.Service
{
    /// <summary>
    /// Answers UDP discovery requests from the teacher console.
    /// Only read-only status information is exposed.
    /// </summary>
    public sealed class DiscoveryResponder : IDisposable
    {
        private readonly Agent _agent;
        private readonly Logger _log;
        private readonly int _port;
        private UdpClient _udp;
        private Thread _thread;
        private volatile bool _running;

        public DiscoveryResponder(Agent agent, Logger log, int port)
        {
            _agent = agent;
            _log = log;
            _port = port;
        }

        public void Start()
        {
            try
            {
                _udp = new UdpClient();
                _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _udp.Client.Bind(new IPEndPoint(IPAddress.Any, _port));
                _udp.Client.ReceiveTimeout = 2000;
            }
            catch (Exception exception)
            {
                _log.Error("Cannot start discovery endpoint on UDP " + _port + ": " + exception.Message);
                _udp = null;
                return;
            }

            _running = true;
            _thread = new Thread(ReceiveLoop)
            {
                IsBackground = true,
                Name = "NetGuardDiscovery"
            };
            _thread.Start();
            _log.Info("Discovery endpoint listening on UDP " + _port);
        }

        public void Dispose()
        {
            _running = false;
            if (_udp != null)
            {
                try
                {
                    _udp.Close();
                }
                catch
                {
                    // ignore
                }

                _udp = null;
            }
        }

        private void ReceiveLoop()
        {
            while (_running)
            {
                try
                {
                    var remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = _udp.Receive(ref remote);
                    string request = Encoding.UTF8.GetString(data).Trim();

                    if (!string.Equals(request, Protocol.DiscoveryRequest, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string reply = Protocol.DiscoveryReplyPrefix + _agent.GetStatusWire();
                    byte[] payload = Encoding.UTF8.GetBytes(reply);
                    _udp.Send(payload, payload.Length, remote);
                }
                catch (SocketException)
                {
                    // receive timeout - just poll the running flag again
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (Exception exception)
                {
                    if (_running)
                    {
                        _log.Warn("Discovery: " + exception.Message);
                    }
                }
            }
        }
    }
}
