using System;
using System.Net;
using System.Net.Http;

namespace NotchWin.Services
{
    /// <summary>
    /// Menyediakan satu SocketsHttpHandler terpusat agar seluruh service berbagi pool koneksi TCP/TLS
    /// dan cache DNS, mengurangi jumlah OS socket/thread handles.
    /// </summary>
    internal static class SharedHttpClient
    {
        public static SocketsHttpHandler Handler { get; } = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(60),
            MaxConnectionsPerServer = 6,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
    }
}
