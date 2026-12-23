using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NetGuard
{
    /// <summary>
    /// Reads and writes single UTF-8 lines over a stream with a read timeout.
    /// </summary>
    public static class LineIo
    {
        private const int MaxLineLength = 64 * 1024;

        public static string ReadLine(Stream stream, int timeoutMs)
        {
            string result = null;
            Exception failure = null;

            Task task = Task.Run(() =>
            {
                try
                {
                    var builder = new StringBuilder(128);
                    while (true)
                    {
                        int value = stream.ReadByte();
                        if (value < 0)
                        {
                            result = builder.Length > 0 ? builder.ToString() : null;
                            return;
                        }

                        if (value == '\n')
                        {
                            result = builder.ToString().TrimEnd('\r');
                            return;
                        }

                        if (builder.Length >= MaxLineLength)
                        {
                            throw new InvalidOperationException("Protocol line is too long");
                        }

                        builder.Append((char)value);
                    }
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });

            if (!task.Wait(timeoutMs))
            {
                throw new TimeoutException("Timed out while reading a protocol line");
            }

            if (failure != null)
            {
                throw failure;
            }

            return result;
        }

        public static void WriteLine(Stream stream, string line)
        {
            byte[] bytes = Encoding.UTF8.GetBytes((line ?? string.Empty) + "\n");
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }
    }

    /// <summary>
    /// Client side of the local named-pipe protocol (used by NetGuardCli).
    /// </summary>
    public static class PipeClient
    {
        public static string Send(string command, string token, int timeoutMs = 5000)
        {
            using (var pipe = new System.IO.Pipes.NamedPipeClientStream(
                       ".", Protocol.PipeName, System.IO.Pipes.PipeDirection.InOut,
                       System.IO.Pipes.PipeOptions.None,
                       System.Security.Principal.TokenImpersonationLevel.Identification))
            {
                pipe.Connect(timeoutMs);

                LineIo.WriteLine(pipe, command);
                string response = LineIo.ReadLine(pipe, timeoutMs);

                if (response != null &&
                    response.StartsWith(Protocol.ChallengePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    string nonce = response.Substring(Protocol.ChallengePrefix.Length).Trim();
                    LineIo.WriteLine(pipe, Protocol.AuthPrefix + Auth.ComputeHmac(token, command, nonce));
                    response = LineIo.ReadLine(pipe, timeoutMs);
                }

                return response;
            }
        }
    }
}
