using System;
using System.IO;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace NetGuard.ConsoleApp
{
    /// <summary>
    /// Sends one command to a remote agent over TCP.
    /// </summary>
    public static class ControlClient
    {
        public static Task<string> SendAsync(string host, int port, string command, string token, int timeoutMs = 5000)
        {
            return Task.Run(() => Send(host, port, command, token, timeoutMs));
        }

        private static string Send(string host, int port, string command, string token, int timeoutMs)
        {
            using (var client = new TcpClient())
            {
                IAsyncResult connectResult = client.BeginConnect(host, port, null, null);
                if (!connectResult.AsyncWaitHandle.WaitOne(timeoutMs))
                {
                    throw new TimeoutException("Не удалось подключиться к " + host + ":" + port);
                }

                client.EndConnect(connectResult);
                client.ReceiveTimeout = timeoutMs;
                client.SendTimeout = timeoutMs;

                using (NetworkStream stream = client.GetStream())
                {
                    LineIo.WriteLine(stream, command);
                    string response = LineIo.ReadLine(stream, timeoutMs);

                    if (response != null &&
                        response.StartsWith(Protocol.ChallengePrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        string nonce = response.Substring(Protocol.ChallengePrefix.Length).Trim();
                        LineIo.WriteLine(stream, Protocol.AuthPrefix + Auth.ComputeHmac(token, command, nonce));
                        response = LineIo.ReadLine(stream, timeoutMs);
                    }

                    return response;
                }
            }
        }
    }
}
