using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace NetGuard.Service
{
    /// <summary>
    /// TCP control endpoint for the teacher console.
    /// Mutating commands require the pre-shared token.
    /// </summary>
    public sealed class TcpServer : IDisposable
    {
        private readonly Agent _agent;
        private readonly Logger _log;
        private readonly int _port;
        private TcpListener _listener;
        private Thread _thread;
        private volatile bool _running;

        public TcpServer(Agent agent, Logger log, int port)
        {
            _agent = agent;
            _log = log;
            _port = port;
        }

        public void Start()
        {
            _running = true;
            _listener = new TcpListener(IPAddress.Any, _port);

            try
            {
                _listener.Start();
            }
            catch (Exception exception)
            {
                _log.Error("Cannot start TCP endpoint on port " + _port + ": " + exception.Message);
                _listener = null;
                return;
            }

            _thread = new Thread(AcceptLoop)
            {
                IsBackground = true,
                Name = "NetGuardTcp"
            };
            _thread.Start();
            _log.Info("TCP control endpoint listening on port " + _port);
        }

        public void Dispose()
        {
            _running = false;
            if (_listener != null)
            {
                try
                {
                    _listener.Stop();
                }
                catch
                {
                    // ignore
                }

                _listener = null;
            }
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (Exception exception)
                {
                    if (_running)
                    {
                        _log.Warn("TCP accept: " + exception.Message);
                        Thread.Sleep(250);
                    }

                    continue;
                }

                ThreadPool.QueueUserWorkItem(HandleClient, client);
            }
        }

        private void HandleClient(object state)
        {
            var client = (TcpClient)state;
            string remote = "tcp";

            try
            {
                remote = client.Client.RemoteEndPoint != null
                    ? client.Client.RemoteEndPoint.ToString()
                    : "tcp";

                client.ReceiveTimeout = 8000;
                client.SendTimeout = 8000;

                using (NetworkStream stream = client.GetStream())
                {
                    _agent.HandleClient(stream, remote, true);
                }
            }
            catch (Exception exception)
            {
                _log.Warn("TCP client " + remote + ": " + exception.Message);
            }
            finally
            {
                try
                {
                    client.Close();
                }
                catch
                {
                    // ignore
                }
            }
        }
    }
}
