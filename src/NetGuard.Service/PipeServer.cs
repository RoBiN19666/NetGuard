using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace NetGuard.Service
{
    /// <summary>
    /// Named pipe endpoint used by NetGuardCli (i.e. by the Veyon buttons).
    /// Authenticated local users may connect; blocking requires no secret,
    /// unblocking requires the pre-shared token (challenge/response).
    /// </summary>
    public sealed class PipeServer : IDisposable
    {
        private readonly Agent _agent;
        private readonly Logger _log;
        private readonly string _pipeName;
        private volatile bool _running;
        private NamedPipeServerStream _waitingPipe;
        private Thread _thread;

        public PipeServer(Agent agent, Logger log)
        {
            _agent = agent;
            _log = log;
            _pipeName = Protocol.PipeName;
        }

        public void Start()
        {
            _running = true;
            _thread = new Thread(AcceptLoop)
            {
                IsBackground = true,
                Name = "NetGuardPipe"
            };
            _thread.Start();
        }

        public void Dispose()
        {
            _running = false;

            NamedPipeServerStream pipe = _waitingPipe;
            _waitingPipe = null;
            if (pipe != null)
            {
                try
                {
                    pipe.Dispose();
                }
                catch
                {
                    // ignore
                }
            }
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                NamedPipeServerStream server = null;
                try
                {
                    server = CreatePipe();
                    _waitingPipe = server;
                    server.WaitForConnection();
                    _waitingPipe = null;

                    NamedPipeServerStream connected = server;
                    server = null;

                    ThreadPool.QueueUserWorkItem(
                        state =>
                        {
                            using (var stream = (NamedPipeServerStream)state)
                            {
                                _agent.HandleClient(stream, "local", false);
                            }
                        }, connected);
                }
                catch (Exception exception)
                {
                    if (_running)
                    {
                        _log.Warn("Pipe server: " + exception.Message);
                        Thread.Sleep(500);
                    }
                }
                finally
                {
                    if (server != null)
                    {
                        server.Dispose();
                    }
                }
            }
        }

        private NamedPipeServerStream CreatePipe()
        {
            var security = new PipeSecurity();

            // The account running the server process needs FILE_CREATE_PIPE_INSTANCE
            // in order to create additional pipe instances.
            WindowsIdentity currentIdentity = WindowsIdentity.GetCurrent();
            if (currentIdentity != null && currentIdentity.User != null)
            {
                security.AddAccessRule(new PipeAccessRule(
                    currentIdentity.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            }

            security.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                PipeAccessRights.FullControl, AccessControlType.Allow));
            // NamedPipeClientStream opens the pipe with GENERIC_READ|GENERIC_WRITE,
            // which also requires SYNCHRONIZE and the attribute rights. Granting
            // only ReadWrite would work for administrators but fail for students.
            const PipeAccessRights ClientRights =
                PipeAccessRights.ReadWrite |
                PipeAccessRights.Synchronize |
                PipeAccessRights.ReadAttributes |
                PipeAccessRights.WriteAttributes |
                PipeAccessRights.ReadExtendedAttributes |
                PipeAccessRights.WriteExtendedAttributes |
                PipeAccessRights.ReadPermissions;

            security.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                ClientRights, AccessControlType.Allow));

            return new NamedPipeServerStream(
                _pipeName,
                PipeDirection.InOut,
                32,
                PipeTransmissionMode.Byte,
                PipeOptions.None,
                4096,
                4096,
                security);
        }
    }
}
