using System.Collections.Generic;

namespace IPTray.Proxy
{
    public sealed class ProxyConnectionGroup
    {
        public string Host;
        public int Connections;
        public ProxyRoute Route;
        public bool HasRule;
        public bool Mixed;
        public bool Inactive;
    }

    public sealed class ProxyConnectionsSnapshot
    {
        public bool Running;
        public string Error;
        public int RuleCount;
        public List<ProxyConnectionGroup> Groups;
        public Dictionary<string, ProxyRoute> Rules;
    }
}
