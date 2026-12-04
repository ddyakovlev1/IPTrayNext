using System;
using System.Threading;

namespace IPTray.System
{
    public static class SingleInstance
    {
        public static IDisposable Acquire(string name)
        {
            try
            {
                bool created;
                Mutex mutex = new Mutex(true, name, out created);
                if (!created)
                {
                    mutex.Dispose();
                    return null;
                }
                return new Holder(mutex);
            }
            catch
            {
                return null;
            }
        }

        private sealed class Holder : IDisposable
        {
            private readonly Mutex _mutex;

            public Holder(Mutex mutex)
            {
                _mutex = mutex;
            }

            public void Dispose()
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch
                {
                }
                _mutex.Dispose();
            }
        }
    }
}
