using System;
using System.Collections.Generic;
using System.Drawing;

namespace Win32.SyncCenter
{
    public sealed class HandlerRegistration
    {
        public Guid Clsid;
        public string Hive;
        public string SubKeyName;
        public string DefaultName;
        public string DefaultIcon;
        public uint? RegistrationFlags;
    }

    public sealed class ItemSnapshot
    {
        public Guid ItemId;
        public string ProviderItemId;
        public bool IsModern;
        public bool IsHandlerLevel;
        public string Name;
        public uint Flags;
        public uint State;
        public bool HasLastUpdateFlag;
        public long LastUpdateFileTime;
        public DateTime? LastUpdateUtc;
        public string LastUpdateDisplay;
        public string TypeLabel;
        public string Comment;
        public bool? Enabled;
        public bool? Connected;
        public uint Capabilities;
        public uint Policies;
        public Bitmap Icon;

        public string Key { get { return !string.IsNullOrEmpty(ProviderItemId) ? ProviderItemId : ItemId.ToString("D"); } }
        public string DisplayId { get { return !string.IsNullOrEmpty(ProviderItemId) ? ProviderItemId : ItemId.ToString("B"); } }
        public string FlagsText { get { return SyncMgrApi.ItemFlagsText(Flags); } }
        public string StateText { get { return State == (uint)SYNCMGRITEMSTATE.CHECKED ? "CHECKED (1)" : "UNCHECKED (0)"; } }
    }

    public sealed class HandlerSnapshot
    {
        public HandlerRegistration Registration;
        public string HandlerId;
        public bool IsModern;
        public string BackendName;
        public uint InitFlags;
        public int CoCreateHr;
        public bool CoCreateOk;
        public int GetHandlerInfoHr;
        public int InitHr;
        public bool InitializeOk;
        public int EnumHr;
        public bool EnumOk;
        public string ComHandlerName;
        public string Name;
        public uint HandlerFlags;
        public string TypeLabel;
        public string Comment;
        public bool? Active;
        public bool? Enabled;
        public bool? Connected;
        public DateTime? LastSyncUtc;
        public string LastSyncDisplay;
        public uint Capabilities;
        public uint Policies;
        public Bitmap Icon;
        public Bitmap Icon32;
        public Bitmap IconHighRes;
        public List<ItemSnapshot> Items = new List<ItemSnapshot>();
        public List<string> Messages = new List<string>();
        public string Error;

        public Guid Clsid { get { return Registration != null ? Registration.Clsid : Guid.Empty; } }
        public string ClsidText { get { return !string.IsNullOrEmpty(HandlerId) ? HandlerId : Clsid.ToString("B"); } }
        public string HandlerKey { get { return !string.IsNullOrEmpty(HandlerId) ? HandlerId : Clsid.ToString("D"); } }
        public string InitFlagsText { get { return SyncMgrApi.InitFlagsText(InitFlags); } }
    }
}
