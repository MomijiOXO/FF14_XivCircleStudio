#nullable enable
using System;
using System.Net;

namespace MediaPlayerCore.YtDlp;

// Keep proxy selection local to the media request. Never modify the game's network settings.
internal static class MediaProxy
{
    internal static string Resolve(string url, bool enabled)
    {
        if (!enabled || !Uri.TryCreate(url, UriKind.Absolute, out var target) ||
            target.Scheme is not ("http" or "https") || target.IsLoopback) return "";
        IWebProxy? system = null;
        try
        {
#pragma warning disable SYSLIB0014
            // HttpClient.DefaultProxy may have cached the settings at game startup.
            system = WebRequest.GetSystemWebProxy();
#pragma warning restore SYSLIB0014
            return Endpoint(system, target);
        }
        catch (Exception ex) when (ex is WebException or InvalidOperationException or
            System.ComponentModel.Win32Exception or FormatException or NotSupportedException)
        {
            return "";
        }
        finally { (system as IDisposable)?.Dispose(); }
    }

    internal static string Endpoint(IWebProxy system, Uri target)
    {
        var proxy = system.GetProxy(target);
        if (proxy == null || proxy == target || !proxy.IsAbsoluteUri || proxy.Scheme != "http" ||
            proxy.UserInfo != "" || proxy.PathAndQuery != "/" || proxy.Fragment != "" ||
            proxy.Port <= 0 || proxy.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
            return "";
        return proxy.GetLeftPart(UriPartial.Authority);
    }
}
