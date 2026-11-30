using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Duet
{
    interface IAwayPortMapper
    {
        IPEndPoint Refresh(int port);
        void Remove();
    }

    sealed class AwayPortMapper : IAwayPortMapper
    {
        string client;
        int external;
        int internalPort;

        static object Get(object target, string property) =>
            target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, null);

        static object Call(object target, string method, params object[] args) =>
            target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, target, args);

        static T WithMappings<T>(Func<object, T> action)
        {
            var type = Type.GetTypeFromProgID("HNetCfg.NATUPnP");
            if (type == null) return default(T);
            var nat = Activator.CreateInstance(type);
            try
            {
                var mappings = Get(nat, "StaticPortMappingCollection");
                if (mappings == null) return default(T);
                try { return action(mappings); }
                finally { Marshal.ReleaseComObject(mappings); }
            }
            finally { Marshal.ReleaseComObject(nat); }
        }

        static bool IsOurs(object mapping, string address, int port) => (string)Get(mapping, "Description") == "Duet"
            && (string)Get(mapping, "InternalClient") == address && (int)Get(mapping, "InternalPort") == port;

        public IPEndPoint Refresh(int port)
        {
            try
            {
                var address = NetworkInterface.GetAllNetworkInterfaces().Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
                    .Select(adapter => adapter.GetIPProperties())
                    .Where(properties => properties.GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork
                        && !gateway.Address.Equals(IPAddress.Any)))
                    .SelectMany(properties => properties.UnicastAddresses)
                    .FirstOrDefault(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
                if (client != address || internalPort != port) Remove();
                return address == null ? null : WithMappings(mappings => Refresh(mappings, address, port));
            }
            catch (Exception error)
            {
                Log.Write("Away port mapping: " + Log.Describe(error));
                return null;
            }
        }

        IPEndPoint Refresh(object mappings, string address, int port)
        {
            var occupied = new HashSet<int>();
            foreach (var mapping in (IEnumerable)mappings)
            {
                try
                {
                    if ((string)Get(mapping, "Protocol") != "TCP") continue;
                    var mappedPort = (int)Get(mapping, "ExternalPort");
                    if (IsOurs(mapping, address, port))
                    {
                        Track(address, port, mappedPort);
                        if (!(bool)Get(mapping, "Enabled")) Call(mapping, "Enable", true);
                        return Endpoint(mapping);
                    }
                    occupied.Add(mappedPort);
                }
                finally { Marshal.ReleaseComObject(mapping); }
            }
            var wanted = occupied.Contains(port)
                ? Enumerable.Range(49152, 65535 - 49152 + 1).FirstOrDefault(candidate => !occupied.Contains(candidate))
                : port;
            if (wanted == 0) return null;
            var created = Call(mappings, "Add", wanted, "TCP", port, address, true, "Duet");
            if (created == null) return null;
            Track(address, port, wanted);
            try { return Endpoint(created); }
            finally { Marshal.ReleaseComObject(created); }
        }

        void Track(string address, int port, int mappedPort)
        {
            client = address;
            internalPort = port;
            external = mappedPort;
        }

        static IPEndPoint Endpoint(object mapping) => IPAddress.TryParse((string)Get(mapping, "ExternalIPAddress"), out var address)
            ? new IPEndPoint(address, (int)Get(mapping, "ExternalPort")) : null;

        public void Remove()
        {
            if (external == 0) return;
            try
            {
                if (WithMappings(mappings =>
                {
                    foreach (var mapping in (IEnumerable)mappings)
                    {
                        try
                        {
                            if ((string)Get(mapping, "Protocol") != "TCP" || (int)Get(mapping, "ExternalPort") != external
                                || !IsOurs(mapping, client, internalPort)) continue;
                            Call(mappings, "Remove", external, "TCP");
                            break;
                        }
                        finally { Marshal.ReleaseComObject(mapping); }
                    }
                    return true;
                })) Track(null, 0, 0);
            }
            catch (Exception error)
            {
                Log.Write("Away port removal: " + Log.Describe(error));
            }
        }
    }
}
