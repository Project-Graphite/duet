using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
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

    sealed class RouterMapping
    {
        public string Protocol, Description, InternalClient, ExternalIPAddress;
        public int ExternalPort, InternalPort;
        public bool Enabled;
    }

    interface IRouterTable
    {
        List<RouterMapping> List();
        void Enable(int externalPort);
        RouterMapping Add(int externalPort, int internalPort, string client);
        void Remove(int externalPort);
    }

    interface IRouter
    {
        T Open<T>(Func<IRouterTable, T> action);
    }

    sealed class AwayMappingRecord
    {
        public string Client;
        public int ExternalPort, InternalPort;
    }

    sealed class UpnpRouter : IRouter
    {
        public T Open<T>(Func<IRouterTable, T> action)
        {
            var type = Type.GetTypeFromProgID("HNetCfg.NATUPnP");
            if (type == null) return default(T);
            var nat = Activator.CreateInstance(type);
            try
            {
                var mappings = Get(nat, "StaticPortMappingCollection");
                if (mappings == null) return default(T);
                try { return action(new UpnpTable(mappings)); }
                finally { Marshal.ReleaseComObject(mappings); }
            }
            finally { Marshal.ReleaseComObject(nat); }
        }

        static object Get(object target, string property) =>
            target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, null);

        static object Call(object target, string method, params object[] args) =>
            target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, target, args);

        sealed class UpnpTable : IRouterTable
        {
            readonly object mappings;

            public UpnpTable(object mappings) => this.mappings = mappings;

            static RouterMapping Read(object mapping)
            {
                var read = new RouterMapping { Protocol = (string)Get(mapping, "Protocol") };
                if (read.Protocol != "TCP") return read;
                read.ExternalPort = (int)Get(mapping, "ExternalPort");
                read.Description = (string)Get(mapping, "Description");
                read.InternalClient = (string)Get(mapping, "InternalClient");
                read.InternalPort = (int)Get(mapping, "InternalPort");
                read.Enabled = (bool)Get(mapping, "Enabled");
                if (read.Description == "Duet") read.ExternalIPAddress = (string)Get(mapping, "ExternalIPAddress");
                return read;
            }

            public List<RouterMapping> List()
            {
                var all = new List<RouterMapping>();
                foreach (var mapping in (IEnumerable)mappings)
                {
                    try { all.Add(Read(mapping)); }
                    finally { Marshal.ReleaseComObject(mapping); }
                }
                return all;
            }

            public void Enable(int externalPort)
            {
                foreach (var mapping in (IEnumerable)mappings)
                {
                    try
                    {
                        if ((string)Get(mapping, "Protocol") == "TCP" && (int)Get(mapping, "ExternalPort") == externalPort) Call(mapping, "Enable", true);
                    }
                    finally { Marshal.ReleaseComObject(mapping); }
                }
            }

            public RouterMapping Add(int externalPort, int internalPort, string client)
            {
                var created = Call(mappings, "Add", externalPort, "TCP", internalPort, client, true, "Duet");
                if (created == null) return null;
                try { return Read(created); }
                finally { Marshal.ReleaseComObject(created); }
            }

            public void Remove(int externalPort) => Call(mappings, "Remove", externalPort, "TCP");
        }
    }

    sealed class AwayPortMapper : IAwayPortMapper
    {
        readonly IRouter router;
        readonly Func<string> gatewayAddress;
        readonly Func<string[]> localAddresses;
        readonly string recordPath;
        AwayMappingRecord owned;

        public AwayPortMapper() : this(new UpnpRouter(), GatewayAddress, LocalAddresses, Path.Combine(Log.DataDir, "away-mapping.json")) { }

        public AwayPortMapper(IRouter router, Func<string> gatewayAddress, Func<string[]> localAddresses, string recordPath)
        {
            this.router = router;
            this.gatewayAddress = gatewayAddress;
            this.localAddresses = localAddresses;
            this.recordPath = recordPath;
            owned = Json.Load<AwayMappingRecord>(recordPath);
            if (owned?.Client == null) owned = null;
        }

        static string[] LocalAddresses() => NetworkInterface.GetAllNetworkInterfaces().SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
            .Where(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork).Select(unicast => unicast.Address.ToString()).ToArray();

        static string GatewayAddress() => NetworkInterface.GetAllNetworkInterfaces().Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
            .Select(adapter => adapter.GetIPProperties())
            .Where(properties => properties.GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork
                && !gateway.Address.Equals(IPAddress.Any)))
            .SelectMany(properties => properties.UnicastAddresses)
            .FirstOrDefault(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();

        public IPEndPoint Refresh(int port)
        {
            try
            {
                var address = gatewayAddress();
                if (owned != null && (owned.Client != address || owned.InternalPort != port))
                {
                    Remove();
                    if (owned != null) return null;
                }
                return address == null ? null : router.Open(table => Refresh(table, address, port));
            }
            catch (Exception error)
            {
                Log.Write("Away port mapping: " + Log.Describe(error));
                return null;
            }
        }

        IPEndPoint Refresh(IRouterTable table, string address, int port)
        {
            var occupied = new HashSet<int>();
            foreach (var mapping in table.List())
            {
                if (mapping.Protocol != "TCP") continue;
                if (mapping.Description == "Duet" && mapping.InternalClient == address && mapping.InternalPort == port)
                {
                    Track(address, port, mapping.ExternalPort);
                    if (!mapping.Enabled) table.Enable(mapping.ExternalPort);
                    return Endpoint(mapping);
                }
                occupied.Add(mapping.ExternalPort);
            }
            var wanted = occupied.Contains(port)
                ? Enumerable.Range(49152, 65535 - 49152 + 1).FirstOrDefault(candidate => !occupied.Contains(candidate))
                : port;
            if (wanted == 0) return null;
            Track(address, port, wanted);
            var created = table.Add(wanted, port, address);
            return created == null ? null : Endpoint(created);
        }

        void Track(string address, int port, int externalPort)
        {
            if (owned != null && owned.Client == address && owned.InternalPort == port && owned.ExternalPort == externalPort) return;
            var record = new AwayMappingRecord { Client = address, ExternalPort = externalPort, InternalPort = port };
            Json.Save(recordPath, record);
            owned = record;
        }

        static IPEndPoint Endpoint(RouterMapping mapping) => IPAddress.TryParse(mapping.ExternalIPAddress, out var address)
            ? new IPEndPoint(address, mapping.ExternalPort) : null;

        public void Remove()
        {
            try
            {
                var local = localAddresses();
                var cleaned = router.Open(table =>
                {
                    foreach (var mapping in table.List().Where(mapping => mapping.Protocol == "TCP" && mapping.Description == "Duet"
                        && (local.Contains(mapping.InternalClient) || owned != null && mapping.ExternalPort == owned.ExternalPort && mapping.InternalClient == owned.Client)).ToList())
                        table.Remove(mapping.ExternalPort);
                    return true;
                });
                if (cleaned)
                {
                    File.Delete(recordPath);
                    owned = null;
                }
            }
            catch (Exception error)
            {
                Log.Write("Away port removal: " + Log.Describe(error));
            }
        }
    }
}
