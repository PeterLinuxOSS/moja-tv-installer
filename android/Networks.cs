// Follows Apps2Samsung.Mobile/Platforms/Android/LocalNetworks.Android.cs, Copyright (C) 2025-2026 Patrick Stel and contributors, GPL-3.0-only.
using System.Net;
using Apps2Samsung.Models;
using Java.Net;

namespace MojaTv.Installer;

/// <summary>The home networks this phone is on. .NET cannot tell on Android, Java can.</summary>
static class Networks
{
    public static List<LocalNetwork> Local()
    {
        var found = new List<LocalNetwork>();
        try
        {
            for (var all = NetworkInterface.NetworkInterfaces; all != null && all.HasMoreElements;)
            {
                if (all.NextElement() is not NetworkInterface one || !one.IsUp || one.IsLoopback) continue;
                foreach (var a in one.InterfaceAddresses ?? [])
                    if (a.Address?.GetAddress() is { Length: 4 } bytes)
                        // A wider network would mean thousands of addresses to try; the TV is nearly always in the same 256.
                        found.Add(new(new IPAddress(bytes), LocalNetwork.MaskFromPrefixLength(Math.Max((int)a.NetworkPrefixLength, 24)), one.Name));
            }
        }
        catch (SocketException) { /* the TV can still be reached by its address */ }
        return [.. found.Where(n => !n.IsWan && n.IsPrivate)];
    }
}
