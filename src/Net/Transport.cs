using System;

namespace NunMP.Net
{
    public abstract class Transport
    {
        public ulong SelfId, HostId;
        public bool IsHost => SelfId == HostId;
        public virtual string Code => null;
        public abstract string Describe { get; }
        public abstract void Send(ulong to, byte[] buf, int len, bool reliable);
        public abstract void Poll(Action<ulong, byte[], int> onMsg);
        public virtual void Shutdown() { }
    }
}
