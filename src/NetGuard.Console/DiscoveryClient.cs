using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace NetGuard.ConsoleApp
{
    public sealed class DiscoveryResult
    {
        public IPAddress Address { get; set; }
        public AgentStatus Status { get; set; }
        public DateTime LastSeen { get; set; }
    }

    /// <summary>
    /// Broadcasts a discovery request and collects agent replies.
    /// Works without any central server: every PC with the NetGuard service
    /// answers with its current state.
    /// </summary>
    public static class DiscoveryClient
    {
        public static List<DiscoveryResult> Scan(int discoveryPort, int timeoutMs, IList<string> knownHosts)
        {
            var results = new Dictionary<string, DiscoveryResult>(StringComparer.OrdinalIgnoreCase);

            using (var udp = new UdpClient())
            {
                try
                {
                    udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    udp.EnableBroadcast = true;
                    udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
                }
                catch
                {
                    return new List<DiscoveryResult>();
                }

                byte[] request = Encoding.UTF8.GetBytes(Protocol.DiscoveryRequest);

                SendToBroadcasts(udp, request, discoveryPort);
                SendToKnownHosts(udp, request, discoveryPort, knownHosts);

                int start = Environment.TickCount;
                int secondSend = start + Math.Max(400, timeoutMs / 2);
                bool sentAgain = false;

                while (true)
                {
                    int elapsed = Environment.TickCount - start;
                    if (elapsed >= timeoutMs)
                    {
                        break;
                    }

                    if (!sentAgain && Environment.TickCount >= secondSend)
                    {
                        SendToBroadcasts(udp, request, discoveryPort);
                        SendToKnownHosts(udp, request, discoveryPort, knownHosts);
                        sentAgain = true;
                    }

                    int remaining = timeoutMs - elapsed;
                    udp.Client.ReceiveTimeout = Math.Max(50, Math.Min(250, remaining));

                    try
                    {
                        var remote = new IPEndPoint(IPAddress.Any, 0);
                        byte[] data = udp.Receive(ref remote);
                        string text = Encoding.UTF8.GetString(data).Trim();

                        if (!text.StartsWith(Protocol.DiscoveryReplyPrefix, StringComparison.Ordinal))
                        {
                            continue;
                        }

                        AgentStatus status = AgentStatus.Parse(text.Substring(Protocol.DiscoveryReplyPrefix.Length));
                        if (status == null)
                        {
                            continue;
                        }

                        string key = remote.Address.ToString();
                        results[key] = new DiscoveryResult
                        {
                            Address = remote.Address,
                            Status = status,
                            LastSeen = DateTime.Now
                        };
                    }
                    catch (SocketException)
                    {
                        // receive timeout
                    }
                }
            }

            return new List<DiscoveryResult>(results.Values);
        }

        private static void SendToBroadcasts(UdpClient udp, byte[] payload, int port)
        {
            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            targets.Add(IPAddress.Broadcast.ToString());

            try
            {
                foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (networkInterface.OperationalStatus != OperationalStatus.Up ||
                        networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    {
                        continue;
                    }

                    foreach (UnicastIPAddressInformation unicast in networkInterface.GetIPProperties().UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask == null)
                        {
                            continue;
                        }

                        byte[] address = unicast.Address.GetAddressBytes();
                        byte[] mask = unicast.IPv4Mask.GetAddressBytes();
                        var broadcast = new byte[4];
                        for (int i = 0; i < 4; i++)
                        {
                            broadcast[i] = (byte)(address[i] | (mask[i] ^ 255));
                        }

                        targets.Add(new IPAddress(broadcast).ToString());
                    }
                }
            }
            catch
            {
                // best effort
            }

            foreach (string target in targets)
            {
                try
                {
                    udp.Send(payload, payload.Length, new IPEndPoint(IPAddress.Parse(target), port));
                }
                catch
                {
                    // broadcast can be unavailable on some adapters
                }
            }
        }

        private static void SendToKnownHosts(UdpClient udp, byte[] payload, int port, IList<string> knownHosts)
        {
            if (knownHosts == null)
            {
                return;
            }

            foreach (string host in knownHosts)
            {
                IPAddress address;
                if (!IPAddress.TryParse((host ?? string.Empty).Trim(), out address))
                {
                    continue;
                }

                try
                {
                    udp.Send(payload, payload.Length, new IPEndPoint(address, port));
                }
                catch
                {
                    // ignore individual hosts
                }
            }
        }
    }
}
