// Copyright 2026 shincad
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

/// Gives the Bluetooth radio its own name, the same way bt-name.ps1 does. Needs administrator rights; Windows reads
/// the name when it starts.
static class BtName
{
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);
    [DllImport("cfgmgr32.dll")]
    static extern int CM_Get_Parent(out uint parent, uint devInst, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_IDW(uint devInst, StringBuilder buffer, int length, uint flags);

    /// The radio is the parent of the Microsoft Bluetooth enumerator (BTH\MS_BTHBRB\…).
    public static string? RadioInstanceId()
    {
        using var enumerators = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\BTH\MS_BTHBRB");
        if (enumerators == null) return null;
        foreach (var instance in enumerators.GetSubKeyNames())
        {
            if (CM_Locate_DevNodeW(out var node, $@"BTH\MS_BTHBRB\{instance}", 0) != 0) continue;
            if (CM_Get_Parent(out var parent, node, 0) != 0) continue;
            var id = new StringBuilder(400);
            if (CM_Get_Device_IDW(parent, id, id.Capacity, 0) == 0) return id.ToString();
        }
        return null;
    }

    public static int Set(string name, bool restore)
    {
        try
        {
            if (!restore && !Regex.IsMatch(name, "^MuseGadget[A-Za-z0-9 ._-]{0,20}$")) return 2;
            var radio = RadioInstanceId();
            if (radio == null) return 3;
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\{radio}\Device Parameters", writable: true);
            if (key == null) return 3;
            if (restore) key.DeleteValue("Local Name", throwOnMissingValue: false);
            else key.SetValue("Local Name", Encoding.UTF8.GetBytes(name), RegistryValueKind.Binary);
            return 0;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return 4;
        }
    }
}
