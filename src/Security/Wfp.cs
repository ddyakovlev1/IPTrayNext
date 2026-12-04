using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace IPTray.Security
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct FWP_BYTE_BLOB
    {
        public uint size;
        public IntPtr data;
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct FWP_VALUE0
    {
        [FieldOffset(0)]
        public int type;
        [FieldOffset(8)]
        public ushort uint16;
        [FieldOffset(8)]
        public IntPtr uint64;
        [FieldOffset(8)]
        public IntPtr byteBlob;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWPM_ACTION0
    {
        public int type;
        public Guid filterType;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWPM_FILTER_CONDITION0
    {
        public Guid fieldKey;
        public int matchType;
        public FWP_VALUE0 conditionValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWPM_DISPLAY_DATA0
    {
        public IntPtr name;
        public IntPtr description;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWPM_FILTER0
    {
        public Guid filterKey;
        public FWPM_DISPLAY_DATA0 displayData;
        public uint flags;
        public IntPtr providerKey;
        public FWP_BYTE_BLOB providerData;
        public Guid layerKey;
        public Guid subLayerKey;
        public FWP_VALUE0 weight;
        public uint numFilterConditions;
        public IntPtr filterCondition;
        public FWPM_ACTION0 action;
        public ulong anonymous1;
        public ulong anonymous2;
        public IntPtr reserved;
        public ulong filterId;
        public FWP_VALUE0 effectiveWeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWPM_SUBLAYER0
    {
        public Guid subLayerKey;
        public FWPM_DISPLAY_DATA0 displayData;
        public uint flags;
        public IntPtr providerKey;
        public FWP_BYTE_BLOB providerData;
        public ushort weight;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FWPM_SESSION0
    {
        public Guid sessionKey;
        public FWPM_DISPLAY_DATA0 displayData;
        public uint flags;
        public uint txnWaitTimeoutInMSec;
        public uint processId;
        public IntPtr sid;
        public IntPtr username;
        public int kernelMode;
    }

    public static class WfpLayout
    {
        public static int FilterSize { get { return Marshal.SizeOf(typeof(FWPM_FILTER0)); } }
        public static int ConditionSize { get { return Marshal.SizeOf(typeof(FWPM_FILTER_CONDITION0)); } }
        public static int ActionSize { get { return Marshal.SizeOf(typeof(FWPM_ACTION0)); } }
        public static int SubLayerSize { get { return Marshal.SizeOf(typeof(FWPM_SUBLAYER0)); } }
        public static int SessionSize { get { return Marshal.SizeOf(typeof(FWPM_SESSION0)); } }
    }

    public enum WfpConditionKind
    {
        None,
        LocalInterface,
        AppId,
        RemotePort
    }

    public sealed class WfpFilterSpec
    {
        public int Layer;
        public bool Block;
        public int Weight;
        public WfpConditionKind Condition;
        public ulong Luid;
        public string AppId;
        public ushort Port;
    }

    public static class WfpFilterPlan
    {
        public const int BlockWeight = 0x1000;
        public const int PermitWeight = 0x2000;

        public static IReadOnlyList<WfpFilterSpec> Build(ulong tunnelLuid, ulong loopbackLuid, IEnumerable<string> appIds)
        {
            List<WfpFilterSpec> specs = new List<WfpFilterSpec>();
            List<string> apps = new List<string>();
            if (appIds != null)
            {
                foreach (string app in appIds)
                {
                    if (!string.IsNullOrEmpty(app) && !apps.Contains(app))
                        apps.Add(app);
                }
            }
            string svchost = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "svchost.exe");

            for (int layer = 4; layer <= 6; layer += 2)
            {
                specs.Add(new WfpFilterSpec { Layer = layer, Block = true, Weight = BlockWeight });

                if (tunnelLuid != 0)
                {
                    specs.Add(new WfpFilterSpec
                    {
                        Layer = layer,
                        Block = false,
                        Weight = PermitWeight,
                        Condition = WfpConditionKind.LocalInterface,
                        Luid = tunnelLuid
                    });
                }
                if (loopbackLuid != 0)
                {
                    specs.Add(new WfpFilterSpec
                    {
                        Layer = layer,
                        Block = false,
                        Weight = PermitWeight,
                        Condition = WfpConditionKind.LocalInterface,
                        Luid = loopbackLuid
                    });
                }
                for (int i = 0; i < apps.Count; i++)
                {
                    specs.Add(new WfpFilterSpec
                    {
                        Layer = layer,
                        Block = false,
                        Weight = PermitWeight,
                        Condition = WfpConditionKind.AppId,
                        AppId = apps[i]
                    });
                }
                ushort[] ports = new ushort[] { 53, 67, 547 };
                for (int i = 0; i < ports.Length; i++)
                {
                    specs.Add(new WfpFilterSpec
                    {
                        Layer = layer,
                        Block = false,
                        Weight = PermitWeight,
                        Condition = WfpConditionKind.RemotePort,
                        AppId = svchost,
                        Port = ports[i]
                    });
                }
            }
            return specs;
        }
    }

    public sealed class WfpException : Exception
    {
        public uint Code { get; private set; }

        public WfpException(uint code) : base("WFP error 0x" + code.ToString("X8"))
        {
            Code = code;
        }
    }

    public sealed class WfpEngine : IKillSwitchEngine
    {
        private const uint RpcAuthnWinnt = 10;
        private const int FwpActionBlock = 0x1001;
        private const int FwpActionPermit = 0x1002;
        private const int FwpMatchEqual = 0;
        private const int FwpUint16 = 2;
        private const int FwpUint64 = 4;
        private const int FwpByteBlobType = 12;
        private const uint SessionDynamic = 1;
        private const uint ErrorAlreadyExists = 0x80320009;
        private const uint ErrorNotFound = 0x80320008;

        private static readonly Guid LayerV4 = new Guid("c38d57d1-05a7-4c33-904f-7fbceee60e82");
        private static readonly Guid LayerV6 = new Guid("4a72393b-319f-44bc-84c3-ba54dcb3b6b4");
        private static readonly Guid ConditionLocalInterface = new Guid("4cd62a49-59c3-4969-b7f3-bda5d32890a4");
        private static readonly Guid ConditionAppId = new Guid("d78e1e87-8644-4ea5-9437-d809ecefc971");
        private static readonly Guid ConditionRemotePort = new Guid("c35a604d-d22b-4e1a-91b4-68f674ee674b");
        private static readonly Guid SublayerKey = new Guid("6f2a7c1e-9b3d-4e5f-8a1b-2c3d4e5f6a7b");

        [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)]
        private static extern uint FwpmEngineOpen0(string serverName, uint authnService, IntPtr authIdentity, ref FWPM_SESSION0 session, out IntPtr engineHandle);

        [DllImport("fwpuclnt.dll")]
        private static extern uint FwpmEngineClose0(IntPtr engineHandle);

        [DllImport("fwpuclnt.dll")]
        private static extern uint FwpmSubLayerAdd0(IntPtr engineHandle, ref FWPM_SUBLAYER0 sublayer, IntPtr sd);

        [DllImport("fwpuclnt.dll")]
        private static extern uint FwpmFilterAdd0(IntPtr engineHandle, ref FWPM_FILTER0 filter, IntPtr sd, out ulong id);

        [DllImport("fwpuclnt.dll")]
        private static extern uint FwpmFilterDeleteById0(IntPtr engineHandle, ulong id);

        [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)]
        private static extern uint FwpmGetAppIdFromFileName0(string fileName, out IntPtr appId);

        [DllImport("fwpuclnt.dll")]
        private static extern void FwpmFreeMemory0(ref IntPtr p);

        private IntPtr _engine;
        private bool _sublayerAdded;
        private List<ulong> _filterIds = new List<ulong>();

        public void Enable(IReadOnlyList<WfpFilterSpec> filters)
        {
            bool opened = false;
            if (_engine == IntPtr.Zero)
            {
                OpenEngine();
                opened = true;
            }

            List<ulong> added = new List<ulong>();
            try
            {
                EnsureSublayer();
                for (int i = 0; i < filters.Count; i++)
                    added.Add(AddFilter(filters[i]));
            }
            catch
            {
                for (int i = 0; i < added.Count; i++)
                    DeleteFilter(added[i]);
                if (opened)
                    CloseEngine();
                throw;
            }

            List<ulong> previous = _filterIds;
            _filterIds = added;
            for (int i = 0; i < previous.Count; i++)
                DeleteFilter(previous[i]);
        }

        public void Disable()
        {
            CloseEngine();
        }

        private void OpenEngine()
        {
            FWPM_SESSION0 session = new FWPM_SESSION0();
            session.flags = SessionDynamic;
            IntPtr name = Marshal.StringToHGlobalUni("IPTray kill switch");
            session.displayData.name = name;
            try
            {
                uint code = FwpmEngineOpen0(null, RpcAuthnWinnt, IntPtr.Zero, ref session, out _engine);
                if (code != 0)
                    throw new WfpException(code);
            }
            finally
            {
                Marshal.FreeHGlobal(name);
            }
        }

        private void EnsureSublayer()
        {
            if (_sublayerAdded)
                return;

            FWPM_SUBLAYER0 sublayer = new FWPM_SUBLAYER0();
            sublayer.subLayerKey = SublayerKey;
            sublayer.weight = 0xFFFF;
            IntPtr name = Marshal.StringToHGlobalUni("IPTray kill switch");
            sublayer.displayData.name = name;
            try
            {
                uint code = FwpmSubLayerAdd0(_engine, ref sublayer, IntPtr.Zero);
                if (code != 0 && code != ErrorAlreadyExists)
                    throw new WfpException(code);
                _sublayerAdded = true;
            }
            finally
            {
                Marshal.FreeHGlobal(name);
            }
        }

        private ulong AddFilter(WfpFilterSpec spec)
        {
            IntPtr name = Marshal.StringToHGlobalUni("IPTray kill switch");
            IntPtr weightPtr = Marshal.AllocHGlobal(8);
            IntPtr conditionsPtr = IntPtr.Zero;
            List<IntPtr> allocated = new List<IntPtr>();
            List<IntPtr> appBlobs = new List<IntPtr>();
            try
            {
                Marshal.WriteInt64(weightPtr, spec.Weight);

                FWPM_FILTER0 filter = new FWPM_FILTER0();
                filter.filterKey = Guid.NewGuid();
                filter.displayData.name = name;
                filter.layerKey = spec.Layer == 4 ? LayerV4 : LayerV6;
                filter.subLayerKey = SublayerKey;
                filter.action.type = spec.Block ? FwpActionBlock : FwpActionPermit;
                filter.weight.type = FwpUint64;
                filter.weight.uint64 = weightPtr;

                List<FWPM_FILTER_CONDITION0> conditions = new List<FWPM_FILTER_CONDITION0>();
                if (spec.Condition == WfpConditionKind.LocalInterface)
                {
                    IntPtr luidPtr = Marshal.AllocHGlobal(8);
                    Marshal.WriteInt64(luidPtr, unchecked((long)spec.Luid));
                    allocated.Add(luidPtr);
                    FWPM_FILTER_CONDITION0 condition = new FWPM_FILTER_CONDITION0();
                    condition.fieldKey = ConditionLocalInterface;
                    condition.matchType = FwpMatchEqual;
                    condition.conditionValue.type = FwpUint64;
                    condition.conditionValue.uint64 = luidPtr;
                    conditions.Add(condition);
                }
                if (spec.Condition == WfpConditionKind.RemotePort)
                {
                    FWPM_FILTER_CONDITION0 condition = new FWPM_FILTER_CONDITION0();
                    condition.fieldKey = ConditionRemotePort;
                    condition.matchType = FwpMatchEqual;
                    condition.conditionValue.type = FwpUint16;
                    condition.conditionValue.uint16 = spec.Port;
                    conditions.Add(condition);
                }
                if (spec.Condition == WfpConditionKind.AppId && !string.IsNullOrEmpty(spec.AppId))
                {
                    IntPtr blob;
                    uint code = FwpmGetAppIdFromFileName0(spec.AppId, out blob);
                    if (code != 0)
                        throw new WfpException(code);
                    appBlobs.Add(blob);
                    FWPM_FILTER_CONDITION0 condition = new FWPM_FILTER_CONDITION0();
                    condition.fieldKey = ConditionAppId;
                    condition.matchType = FwpMatchEqual;
                    condition.conditionValue.type = FwpByteBlobType;
                    condition.conditionValue.byteBlob = blob;
                    conditions.Add(condition);
                }

                if (conditions.Count > 0)
                {
                    int size = Marshal.SizeOf(typeof(FWPM_FILTER_CONDITION0));
                    conditionsPtr = Marshal.AllocHGlobal(size * conditions.Count);
                    for (int i = 0; i < conditions.Count; i++)
                        Marshal.StructureToPtr(conditions[i], (IntPtr)((long)conditionsPtr + i * size), false);
                    filter.numFilterConditions = (uint)conditions.Count;
                    filter.filterCondition = conditionsPtr;
                }

                ulong id;
                uint addCode = FwpmFilterAdd0(_engine, ref filter, IntPtr.Zero, out id);
                if (addCode != 0)
                    throw new WfpException(addCode);
                return id;
            }
            finally
            {
                Marshal.FreeHGlobal(name);
                Marshal.FreeHGlobal(weightPtr);
                if (conditionsPtr != IntPtr.Zero)
                    Marshal.FreeHGlobal(conditionsPtr);
                for (int i = 0; i < allocated.Count; i++)
                    Marshal.FreeHGlobal(allocated[i]);
                for (int i = 0; i < appBlobs.Count; i++)
                {
                    IntPtr blob = appBlobs[i];
                    FwpmFreeMemory0(ref blob);
                }
            }
        }

        private void DeleteFilter(ulong id)
        {
            try
            {
                uint code = FwpmFilterDeleteById0(_engine, id);
                if (code != 0 && code != ErrorNotFound)
                    throw new WfpException(code);
            }
            catch
            {
            }
        }

        private void CloseEngine()
        {
            List<ulong> ids = _filterIds;
            _filterIds = new List<ulong>();
            _sublayerAdded = false;
            if (_engine != IntPtr.Zero)
            {
                try { FwpmEngineClose0(_engine); }
                catch { }
                _engine = IntPtr.Zero;
            }
            ids.Clear();
        }
    }
}
