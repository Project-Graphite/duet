using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Duet
{
    static class AwayEndpoints
    {
        public static string Normalize(string address)
        {
            if (string.IsNullOrWhiteSpace(address)) return "";
            address = address.Trim();
            if (address.IndexOfAny(new[] { '/', '\\', '@', '?', '#', '%', ' ', '\t', '\r', '\n' }) >= 0) return null;
            string host = address, rest = "";
            if (address[0] == '[')
            {
                var close = address.IndexOf(']');
                if (close < 0) return null;
                host = address.Substring(1, close - 1);
                rest = address.Substring(close + 1);
            }
            else if (address.Count(character => character == ':') == 1)
            {
                host = address.Substring(0, address.IndexOf(':'));
                rest = address.Substring(host.Length);
            }
            var port = AwayListener.Port;
            if (rest != "" && (rest[0] != ':' || !int.TryParse(rest.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port < 1 || port > 65535)) return null;
            if (host.IndexOf(':') >= 0)
                return IPAddress.TryParse(host, out var ip) && ip.AddressFamily == AddressFamily.InterNetworkV6 && ip.ScopeId == 0 ? Format(ip, port) : null;
            return Uri.TryCreate("tcp://" + host, UriKind.Absolute, out var uri) && (uri.HostNameType == UriHostNameType.Dns || uri.HostNameType == UriHostNameType.IPv4)
                ? uri.IdnHost + ":" + port.ToString(CultureInfo.InvariantCulture) : null;
        }

        public static string Format(IPAddress address, int port) => new IPEndPoint(address, port).ToString();

        public static bool PublicIPv4(IPAddress address)
        {
            var bytes = address.GetAddressBytes();
            return bytes.Length == 4 && bytes[0] > 0 && bytes[0] < 224 && bytes[0] != 10 && bytes[0] != 127
                && !(bytes[0] == 169 && bytes[1] == 254)
                && !(bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                && !(bytes[0] == 192 && bytes[1] == 168)
                && !(bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127);
        }

        public static string[] GlobalIPv6(int port)
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                    .Where(address => address.Address.AddressFamily == AddressFamily.InterNetworkV6
                        && (address.Address.GetAddressBytes()[0] & 0xe0) == 0x20 && !address.IsTransient
                        && (address.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Preferred
                            || address.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Deprecated))
                    .Select(address => Format(address.Address, port)).Distinct().OrderBy(address => address, StringComparer.Ordinal).ToArray();
            }
            catch (NetworkInformationException error)
            {
                Log.Write("Away IPv6 addresses: " + Log.Describe(error));
                return new string[0];
            }
        }
    }
}
