using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Gta6Unlocked
{
    internal enum Ps5Found { Awake, Standby, NoAnswer }

    internal sealed class Ps5ProbeResult
    {
        public Ps5Found State = Ps5Found.NoAnswer;
        public bool ByName, ById;
        public int OtherReplies;
        public int Targets;
    }

    // Finds the paired PS5 on the local network with the PS5's own discovery message. This only asks
    // "who is there"; it does not wake the PS5 or connect to it.
    internal static class Ps5Probe
    {
        const int Port = 9302;
        static readonly byte[] Search = Encoding.ASCII.GetBytes("SRCH * HTTP/1.1\ndevice-discovery-protocol-version:00030010\n");

        public static List<IPAddress> BroadcastAddresses()
        {
            var list = new List<IPAddress> { IPAddress.Broadcast };
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                        byte[] ip = ua.Address.GetAddressBytes(), mask = ua.IPv4Mask.GetAddressBytes();
                        if (mask.All(b => b == 0)) continue;
                        var b4 = new byte[4];
                        for (int i = 0; i < 4; i++) b4[i] = (byte)(ip[i] | ~mask[i]);
                        var addr = new IPAddress(b4);
                        if (!list.Contains(addr)) list.Add(addr);
                    }
                }
            }
            catch (Exception) { }
            return list;
        }

        // Asks every local network for PS5s, again every 5 seconds, until the paired one answers or time runs out.
        public static Ps5ProbeResult Find(string nickname, string serverMac, int timeoutMs, CancellationToken ct)
        {
            var result = new Ps5ProbeResult();
            var targets = BroadcastAddresses();
            result.Targets = targets.Count;
            using (var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)))
            {
                udp.EnableBroadcast = true;
                udp.Client.ReceiveTimeout = 500;
                var clock = Stopwatch.StartNew();
                long lastSend = long.MinValue / 2;
                while (clock.ElapsedMilliseconds < timeoutMs)
                {
                    ct.ThrowIfCancellationRequested();
                    if (clock.ElapsedMilliseconds - lastSend >= 5000)
                    {
                        foreach (var t in targets)
                        {
                            try { udp.Send(Search, Search.Length, new IPEndPoint(t, Port)); }
                            catch (SocketException) { }
                        }
                        lastSend = clock.ElapsedMilliseconds;
                    }
                    try
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        var reply = StreamChecks.ParseDiscovery(Encoding.ASCII.GetString(udp.Receive(ref from)));
                        if (reply == null) continue;
                        bool byName = StreamChecks.MatchesByName(reply, nickname), byId = StreamChecks.MatchesById(reply, serverMac);
                        if (!byName && !byId) { result.OtherReplies++; continue; }
                        result.ByName = byName;
                        result.ById = byId;
                        result.State = reply.Awake ? Ps5Found.Awake : Ps5Found.Standby;
                        return result;
                    }
                    catch (SocketException) { }
                }
            }
            return result;
        }
    }
}
