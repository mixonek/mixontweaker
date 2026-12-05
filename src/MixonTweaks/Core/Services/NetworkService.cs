using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Services;

/// <summary>A public DNS service.</summary>
public sealed record DnsProvider(string Id, string Name, string Description, IReadOnlyList<string> IPv4, IReadOnlyList<string> IPv6)
{
    public static IReadOnlyList<DnsProvider> All { get; } = new[]
    {
        new DnsProvider("cloudflare", "Cloudflare", "Fast, no filtering.", new[] { "1.1.1.1", "1.0.0.1" }, new[] { "2606:4700:4700::1111", "2606:4700:4700::1001" }),
        new DnsProvider("cloudflare-malware", "Cloudflare (malware blocking)", "Blocks known malware domains.", new[] { "1.1.1.2", "1.0.0.2" }, new[] { "2606:4700:4700::1112", "2606:4700:4700::1002" }),
        new DnsProvider("cloudflare-family", "Cloudflare (malware + adult content blocking)", "Blocks malware and adult content.", new[] { "1.1.1.3", "1.0.0.3" }, new[] { "2606:4700:4700::1113", "2606:4700:4700::1003" }),
        new DnsProvider("google", "Google Public DNS", "Fast, no filtering.", new[] { "8.8.8.8", "8.8.4.4" }, new[] { "2001:4860:4860::8888", "2001:4860:4860::8844" }),
        new DnsProvider("quad9", "Quad9", "Blocks known malicious domains, privacy focused.", new[] { "9.9.9.9", "149.112.112.112" }, new[] { "2620:fe::fe", "2620:fe::9" }),
        new DnsProvider("adguard", "AdGuard DNS", "Blocks ads and trackers.", new[] { "94.140.14.14", "94.140.15.15" }, new[] { "2a10:50c0::ad1:ff", "2a10:50c0::ad2:ff" }),
        new DnsProvider("adguard-family", "AdGuard DNS (family)", "Blocks ads, trackers and adult content; enforces safe search.", new[] { "94.140.14.15", "94.140.15.16" }, new[] { "2a10:50c0::bad1:ff", "2a10:50c0::bad2:ff" }),
        new DnsProvider("opendns", "OpenDNS", "Cisco OpenDNS, no filtering by default.", new[] { "208.67.222.222", "208.67.220.220" }, new[] { "2620:119:35::35", "2620:119:53::53" }),
        new DnsProvider("opendns-family", "OpenDNS FamilyShield", "Blocks adult content.", new[] { "208.67.222.123", "208.67.220.123" }, new[] { "2620:119:35::123", "2620:119:53::123" }),
    };
}

/// <summary>A network adapter with its IPv4 configuration.</summary>
public sealed record NetworkAdapter(
    int Index,
    string Name,
    string Description,
    string Status,
    string Mac,
    string LinkSpeed,
    string InterfaceGuid,
    bool Dhcp,
    string? IPv4,
    int PrefixLength,
    string? Gateway,
    IReadOnlyList<string> DnsV4,
    IReadOnlyList<string> DnsV6,
    bool StaticDns)
{
    public bool IsUp => string.Equals(Status, "Up", StringComparison.OrdinalIgnoreCase);

    public string DnsDisplay => DnsV4.Count + DnsV6.Count == 0 ? "none" : string.Join(", ", DnsV4.Concat(DnsV6));

    public string AddressDisplay => IPv4 is null ? "no IPv4 address" : $"{IPv4}/{PrefixLength}{(Dhcp ? " (DHCP)" : " (static)")}";
}

/// <summary>Adapters, DNS, static IP, and the usual network fix commands.</summary>
public sealed class NetworkService
{
    private const string ListScript = """
        $list = foreach ($a in Get-NetAdapter -ErrorAction SilentlyContinue | Sort-Object ifIndex) {
          $ip = Get-NetIPAddress -InterfaceIndex $a.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.AddressState -eq 'Preferred' } | Select-Object -First 1
          $if = Get-NetIPInterface -InterfaceIndex $a.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue
          $gw = Get-NetRoute -InterfaceIndex $a.ifIndex -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Sort-Object RouteMetric | Select-Object -First 1
          $d4 = (Get-DnsClientServerAddress -InterfaceIndex $a.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue).ServerAddresses
          $d6 = (Get-DnsClientServerAddress -InterfaceIndex $a.ifIndex -AddressFamily IPv6 -ErrorAction SilentlyContinue).ServerAddresses
          $ns = (Get-ItemProperty -Path ('HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\' + $a.InterfaceGuid) -Name NameServer -ErrorAction SilentlyContinue).NameServer
          [pscustomobject]@{
            Index = [int]$a.ifIndex; Name = [string]$a.Name; Description = [string]$a.InterfaceDescription; Status = [string]$a.Status
            Mac = [string]$a.MacAddress; Speed = [string]$a.LinkSpeed; Guid = [string]$a.InterfaceGuid
            Dhcp = ([string]$if.Dhcp -eq 'Enabled'); IPv4 = [string]$ip.IPAddress; Prefix = [int]$ip.PrefixLength; Gateway = [string]$gw.NextHop
            Dns4 = @($d4); Dns6 = @($d6); StaticDns = -not [string]::IsNullOrWhiteSpace($ns)
          }
        }
        ConvertTo-Json -InputObject @($list) -Depth 3 -Compress
        """;

    private readonly ICommandRunner _commands;
    private readonly IHostsFile _hosts;
    private readonly ILogger _log;
    private readonly string _backupDirectory;

    public NetworkService(ICommandRunner commands, IHostsFile hosts, ILogger log, string backupDirectory)
    {
        _commands = commands;
        _hosts = hosts;
        _log = log;
        _backupDirectory = Path.Combine(backupDirectory, "Network");
    }

    public async Task<IReadOnlyList<NetworkAdapter>> GetAdaptersAsync(CancellationToken token)
    {
        var result = await _commands.RunAsync(CommandSpec.PowerShell(ListScript, "list network adapters") with { LogOutput = false }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return ParseAdapters(result.StdOut);
    }

    public static IReadOnlyList<NetworkAdapter> ParseAdapters(string json)
    {
        var start = json.IndexOf('[', StringComparison.Ordinal);
        if (start < 0)
        {
            return Array.Empty<NetworkAdapter>();
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json[start..]);
        }
        catch (JsonException)
        {
            return Array.Empty<NetworkAdapter>();
        }

        if (root is not JsonArray array)
        {
            return Array.Empty<NetworkAdapter>();
        }

        var list = new List<NetworkAdapter>();
        foreach (var node in array.OfType<JsonObject>())
        {
            var ip = Str(node, "IPv4");
            var gateway = Str(node, "Gateway");
            list.Add(new NetworkAdapter(
                Int(node, "Index"),
                Str(node, "Name") ?? "Adapter",
                Str(node, "Description") ?? string.Empty,
                Str(node, "Status") ?? "Unknown",
                Str(node, "Mac") ?? string.Empty,
                Str(node, "Speed") ?? string.Empty,
                Str(node, "Guid") ?? string.Empty,
                node["Dhcp"] is JsonValue d && d.TryGetValue<bool>(out var dhcp) && dhcp,
                string.IsNullOrWhiteSpace(ip) ? null : ip,
                Int(node, "Prefix"),
                string.IsNullOrWhiteSpace(gateway) ? null : gateway,
                Strings(node, "Dns4"),
                Strings(node, "Dns6"),
                node["StaticDns"] is JsonValue s && s.TryGetValue<bool>(out var st) && st));
        }

        return list;
    }

    /// <summary>Sets DNS servers on an adapter. A null provider returns to automatic (DHCP) DNS.</summary>
    public async Task<ToolResult> SetDnsAsync(NetworkAdapter adapter, DnsProvider? provider, bool includeIPv6, CancellationToken token)
    {
        SaveOriginal(adapter);
        string script;
        if (provider is null)
        {
            script = $"Set-DnsClientServerAddress -InterfaceIndex {adapter.Index} -ResetServerAddresses -ErrorAction Stop";
        }
        else
        {
            var servers = provider.IPv4.Concat(includeIPv6 ? provider.IPv6 : Array.Empty<string>());
            script = $"Set-DnsClientServerAddress -InterfaceIndex {adapter.Index} -ServerAddresses @({string.Join(",", servers.Select(CommandSpec.PsQuote))}) -ErrorAction Stop";
        }

        var result = await _commands.RunAsync(CommandSpec.PowerShell(script + "; Clear-DnsClientCache", $"set DNS on {adapter.Name}"), token).ConfigureAwait(false);
        return result.ExitCode == 0
            ? ToolResult.Ok(provider is null ? $"{adapter.Name} uses automatic DNS again." : $"{adapter.Name} now uses {provider.Name}.")
            : ToolResult.Fail($"DNS could not be changed: {RepairService.LastMeaningfulLine(result.Combined)}");
    }

    /// <summary>Checks a static IPv4 configuration. Returns an error text or null when valid.</summary>
    public static string? ValidateStatic(string address, int prefix, string? gateway, IReadOnlyList<string> dns)
    {
        if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork || address.Count(c => c == '.') != 3)
        {
            return "The IP address is not a valid IPv4 address.";
        }

        if (prefix is < 1 or > 32)
        {
            return "The subnet prefix length must be between 1 and 32.";
        }

        var bytes = ip.GetAddressBytes();
        if (bytes[0] is 0 or 127 or >= 224)
        {
            return "The IP address cannot be a loopback, multicast or reserved address.";
        }

        if (!string.IsNullOrWhiteSpace(gateway))
        {
            if (!IPAddress.TryParse(gateway, out var gw) || gw.AddressFamily != AddressFamily.InterNetwork || gateway.Count(c => c == '.') != 3)
            {
                return "The gateway is not a valid IPv4 address.";
            }

            if (Network(ip, prefix) != Network(gw, prefix))
            {
                return "The gateway is not in the same subnet as the IP address.";
            }

            if (gw.Equals(ip))
            {
                return "The gateway cannot be the same as the IP address.";
            }
        }

        foreach (var server in dns)
        {
            if (!IPAddress.TryParse(server, out _))
            {
                return $"\"{server}\" is not a valid DNS server address.";
            }
        }

        return null;
    }

    /// <summary>Converts a subnet mask (255.255.255.0) to a prefix length, or null when invalid.</summary>
    public static int? MaskToPrefix(string mask)
    {
        if (!IPAddress.TryParse(mask, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            return null;
        }

        var value = BitConverter.ToUInt32(ip.GetAddressBytes().Reverse().ToArray(), 0);
        var prefix = 0;
        while (prefix < 32 && (value & (1u << (31 - prefix))) != 0)
        {
            prefix++;
        }

        var expected = prefix == 0 ? 0u : uint.MaxValue << (32 - prefix);
        return value == expected ? prefix : null;
    }

    public async Task<ToolResult> SetStaticAsync(NetworkAdapter adapter, string address, int prefix, string? gateway, IReadOnlyList<string> dns, CancellationToken token)
    {
        var error = ValidateStatic(address, prefix, gateway, dns);
        if (error is not null)
        {
            return ToolResult.Fail(error);
        }

        SaveOriginal(adapter);
        var script = $"""
            $i = {adapter.Index}
            Set-NetIPInterface -InterfaceIndex $i -AddressFamily IPv4 -Dhcp Disabled -ErrorAction Stop
            Get-NetIPAddress -InterfaceIndex $i -AddressFamily IPv4 -ErrorAction SilentlyContinue | Remove-NetIPAddress -Confirm:$false -ErrorAction SilentlyContinue
            Get-NetRoute -InterfaceIndex $i -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Remove-NetRoute -Confirm:$false -ErrorAction SilentlyContinue
            {(string.IsNullOrWhiteSpace(gateway)
                ? $"New-NetIPAddress -InterfaceIndex $i -IPAddress {CommandSpec.PsQuote(address)} -PrefixLength {prefix} -ErrorAction Stop | Out-Null"
                : $"New-NetIPAddress -InterfaceIndex $i -IPAddress {CommandSpec.PsQuote(address)} -PrefixLength {prefix} -DefaultGateway {CommandSpec.PsQuote(gateway)} -ErrorAction Stop | Out-Null")}
            {(dns.Count > 0
                ? $"Set-DnsClientServerAddress -InterfaceIndex $i -ServerAddresses @({string.Join(",", dns.Select(CommandSpec.PsQuote))}) -ErrorAction Stop"
                : string.Empty)}
            'OK'
            """;
        var result = await _commands.RunAsync(CommandSpec.PowerShell(script, $"set static IP on {adapter.Name}"), token).ConfigureAwait(false);
        if (result.ExitCode == 0 && result.StdOut.Contains("OK", StringComparison.Ordinal))
        {
            return ToolResult.Ok($"{adapter.Name} now uses {address}/{prefix}.");
        }

        _log.Warn("Static IP failed; switching the adapter back to DHCP.");
        await SetDhcpAsync(adapter, false, CancellationToken.None).ConfigureAwait(false);
        return ToolResult.Fail($"The static address could not be set, so DHCP was turned back on: {RepairService.LastMeaningfulLine(result.Combined)}");
    }

    public async Task<ToolResult> SetDhcpAsync(NetworkAdapter adapter, bool resetDns, CancellationToken token)
    {
        SaveOriginal(adapter);
        var script = $"""
            $i = {adapter.Index}
            Get-NetRoute -InterfaceIndex $i -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Remove-NetRoute -Confirm:$false -ErrorAction SilentlyContinue
            Set-NetIPInterface -InterfaceIndex $i -AddressFamily IPv4 -Dhcp Enabled -ErrorAction Stop
            {(resetDns ? "Set-DnsClientServerAddress -InterfaceIndex $i -ResetServerAddresses -ErrorAction Stop" : string.Empty)}
            'OK'
            """;
        var result = await _commands.RunAsync(CommandSpec.PowerShell(script, $"enable DHCP on {adapter.Name}"), token).ConfigureAwait(false);
        if (result.ExitCode != 0 || !result.StdOut.Contains("OK", StringComparison.Ordinal))
        {
            return ToolResult.Fail($"DHCP could not be enabled: {RepairService.LastMeaningfulLine(result.Combined)}");
        }

        await _commands.RunAsync(CommandSpec.System32("ipconfig.exe", "/renew", adapter.Name) with { Timeout = TimeSpan.FromMinutes(2) }, token).ConfigureAwait(false);
        return ToolResult.Ok($"{adapter.Name} gets its address automatically (DHCP).");
    }

    public bool HasBackup(NetworkAdapter adapter) => File.Exists(BackupFile(adapter));

    /// <summary>Restores the IP and DNS configuration saved before MixonTweaks first changed the adapter.</summary>
    public async Task<ToolResult> RestoreOriginalAsync(NetworkAdapter adapter, CancellationToken token)
    {
        var file = BackupFile(adapter);
        if (!File.Exists(file))
        {
            return ToolResult.Fail("There is no saved configuration for this adapter.");
        }

        NetworkAdapter? original;
        try
        {
            var parsed = ParseAdapters("[" + await File.ReadAllTextAsync(file, token).ConfigureAwait(false) + "]");
            original = parsed.Count > 0 ? parsed[0] : null;
        }
        catch (IOException ex)
        {
            return ToolResult.Fail($"The saved configuration could not be read: {ex.Message}");
        }

        if (original is null)
        {
            return ToolResult.Fail("The saved configuration is damaged.");
        }

        ToolResult result;
        if (original.Dhcp || original.IPv4 is null)
        {
            result = await SetDhcpAsync(adapter, false, token).ConfigureAwait(false);
        }
        else
        {
            result = await SetStaticAsync(adapter, original.IPv4, original.PrefixLength, original.Gateway, Array.Empty<string>(), token).ConfigureAwait(false);
        }

        if (!result.Success)
        {
            return result;
        }

        var dns = await SetDnsAsync(adapter, original.StaticDns ? new DnsProvider("original", "the original DNS servers", string.Empty, original.DnsV4, original.DnsV6) : null, true, token).ConfigureAwait(false);
        if (!dns.Success)
        {
            return dns;
        }

        File.Delete(file);
        return ToolResult.Ok($"{adapter.Name} was restored to its original configuration.");
    }

    public IReadOnlyList<MaintenanceOperation> Operations() => new[]
    {
        Op("net.flush-dns", "Flush DNS cache", "Clears cached name lookups (ipconfig /flushdns). Fixes sites that moved to a new address.", "", CommandSpec.System32("ipconfig.exe", "/flushdns"), false),
        Op("net.release-renew", "Release and renew IP address", "Gets a new address from the router on all DHCP adapters. The connection drops for a few seconds.", "", null, false),
        Op("net.winsock-reset", "Reset Winsock", "Resets the Winsock catalog (netsh winsock reset). Fixes broken connections caused by old VPN or security software. Restart required.", "", CommandSpec.System32("netsh.exe", "winsock", "reset"), true),
        Op("net.ip-reset", "Reset TCP/IP stack", "Resets TCP/IP settings to defaults (netsh int ip reset). Static IP settings are lost. Restart required.", "", CommandSpec.System32("netsh.exe", "int", "ip", "reset"), true),
        new MaintenanceOperation
        {
            Id = "net.hosts-reset", Group = "Network", Name = "Restore default hosts file", Glyph = "",
            Description = "Replaces the hosts file with the Windows default. A copy of the current file is saved in Backups\\Network. Entries added by MixonTweaks tweaks are removed too.",
            Confirmation = "All entries in the hosts file will be removed (a backup copy is kept). Continue?",
            Run = (output, token) => Task.FromResult(ResetHosts(output)),
        },
    };

    private MaintenanceOperation Op(string id, string name, string description, string glyph, CommandSpec? spec, bool reboot) => new()
    {
        Id = id,
        Group = "Network",
        Name = name,
        Description = description,
        Glyph = glyph,
        Run = async (output, token) =>
        {
            if (spec is null)
            {
                var release = await _commands.RunAsync(CommandSpec.System32("ipconfig.exe", "/release") with { OnOutput = output, Timeout = TimeSpan.FromMinutes(2) }, token).ConfigureAwait(false);
                var renew = await _commands.RunAsync(CommandSpec.System32("ipconfig.exe", "/renew") with { OnOutput = output, Timeout = TimeSpan.FromMinutes(2) }, token).ConfigureAwait(false);
                return release.ExitCode == 0 && renew.ExitCode == 0
                    ? ToolResult.Ok("Addresses were renewed.")
                    : ToolResult.Fail($"ipconfig release exit code {release.ExitCode}, renew exit code {renew.ExitCode}. Adapters without DHCP report errors here.");
            }

            var result = await _commands.RunAsync(spec with { OnOutput = output }, token).ConfigureAwait(false);
            return result.ExitCode == 0
                ? ToolResult.Ok($"{name} done.{(reboot ? " Restart the PC." : string.Empty)}", reboot)
                : ToolResult.Fail($"Exit code {result.ExitCode}. {RepairService.LastMeaningfulLine(result.Combined)}");
        },
    };

    public const string DefaultHosts = """
        # Copyright (c) 1993-2009 Microsoft Corp.
        #
        # This is a sample HOSTS file used by Microsoft TCP/IP for Windows.
        #
        # This file contains the mappings of IP addresses to host names. Each
        # entry should be kept on an individual line. The IP address should
        # be placed in the first column followed by the corresponding host name.
        # The IP address and the host name should be separated by at least one
        # space.
        #
        # Additionally, comments (such as these) may be inserted on individual
        # lines or following the machine name denoted by a '#' symbol.
        #
        # For example:
        #
        #      102.54.94.97     rhino.acme.com          # source server
        #       38.25.63.10     x.acme.com              # x client host

        # localhost name resolution is handled within DNS itself.
        #	127.0.0.1       localhost
        #	::1             localhost

        """;

    private ToolResult ResetHosts(Action<string> output)
    {
        try
        {
            var current = _hosts.Read();
            Directory.CreateDirectory(_backupDirectory);
            var copy = Path.Combine(_backupDirectory, $"hosts_{DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}.bak");
            File.WriteAllText(copy, current);
            _hosts.Write(DefaultHosts.Replace("\n", "\r\n", StringComparison.Ordinal).Replace("\r\r\n", "\r\n", StringComparison.Ordinal));
            output($"Backup saved to {copy}");
            _log.Info($"Hosts file reset to default; previous content saved to {copy}");
            return ToolResult.Ok("The hosts file was restored to the Windows default.", false, copy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Hosts file could not be reset", ex);
            return ToolResult.Fail($"The hosts file could not be written: {ex.Message}. Security software may be protecting it.");
        }
    }

    private void SaveOriginal(NetworkAdapter adapter)
    {
        var file = BackupFile(adapter);
        if (File.Exists(file))
        {
            return;
        }

        Directory.CreateDirectory(_backupDirectory);
        var json = new JsonObject
        {
            ["Index"] = adapter.Index,
            ["Name"] = adapter.Name,
            ["Description"] = adapter.Description,
            ["Status"] = adapter.Status,
            ["Mac"] = adapter.Mac,
            ["Speed"] = adapter.LinkSpeed,
            ["Guid"] = adapter.InterfaceGuid,
            ["Dhcp"] = adapter.Dhcp,
            ["IPv4"] = adapter.IPv4,
            ["Prefix"] = adapter.PrefixLength,
            ["Gateway"] = adapter.Gateway,
            ["Dns4"] = new JsonArray(adapter.DnsV4.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray()),
            ["Dns6"] = new JsonArray(adapter.DnsV6.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray()),
            ["StaticDns"] = adapter.StaticDns,
        };
        File.WriteAllText(file, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        _log.Info($"Saved original network configuration of {adapter.Name} to {file}");
    }

    private string BackupFile(NetworkAdapter adapter)
    {
        var key = string.IsNullOrWhiteSpace(adapter.InterfaceGuid) ? adapter.Mac.Replace("-", string.Empty, StringComparison.Ordinal) : adapter.InterfaceGuid.Trim('{', '}');
        return Path.Combine(_backupDirectory, $"adapter_{key}.json");
    }

    private static uint Network(IPAddress ip, int prefix)
    {
        var value = BitConverter.ToUInt32(ip.GetAddressBytes().Reverse().ToArray(), 0);
        var mask = prefix == 0 ? 0u : uint.MaxValue << (32 - prefix);
        return value & mask;
    }

    private static string? Str(JsonObject node, string name) =>
        node[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static int Int(JsonObject node, string name) =>
        node[name] is JsonValue v && v.TryGetValue<int>(out var i) ? i : 0;

    private static IReadOnlyList<string> Strings(JsonObject node, string name)
    {
        if (node[name] is JsonArray array)
        {
            return array.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>().Where(s => s.Length > 0).ToList();
        }

        return node[name] is JsonValue single && single.TryGetValue<string>(out var one) && one.Length > 0 ? new[] { one } : Array.Empty<string>();
    }
}
