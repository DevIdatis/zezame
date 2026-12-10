using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Zezame.Api.Monitoring {
    /// <summary>
    /// Cabeceras X-Forwarded-* de los proxies de confianza (ReverseProxy:KnownProxies con IPs,
    /// ReverseProxy:KnownNetworks con redes CIDR; listas separadas por comas).
    /// Sin ninguno configurado devuelve null y no se procesan (comportamiento por defecto).
    /// </summary>
    public static class ReverseProxySettings {
        public static ForwardedHeadersOptions? Build(IConfiguration config) {
            var proxies = Split(config["ReverseProxy:KnownProxies"]);
            var networks = Split(config["ReverseProxy:KnownNetworks"]);
            if (proxies.Length == 0 && networks.Length == 0) return null;

            var options = new ForwardedHeadersOptions {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
                // Solo el último salto (el del proxy de confianza): no se cree lo que añada el cliente.
                ForwardLimit = 1,
            };
            options.KnownProxies.Clear();
            options.KnownNetworks.Clear();
            foreach (var p in proxies)
                options.KnownProxies.Add(IPAddress.TryParse(p, out var ip)
                    ? ip
                    : throw new InvalidOperationException($"ReverseProxy:KnownProxies: «{p}» no es una IP válida."));
            foreach (var n in networks) {
                if (!System.Net.IPNetwork.TryParse(n, out var net))
                    throw new InvalidOperationException($"ReverseProxy:KnownNetworks: «{n}» no es una red CIDR válida (p. ej. 172.18.0.0/16).");
                options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(net.BaseAddress, net.PrefixLength));
            }
            return options;
        }

        private static string[] Split(string? value)
            => (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
