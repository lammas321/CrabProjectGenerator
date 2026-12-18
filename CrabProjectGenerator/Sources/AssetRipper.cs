using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace CrabProjectGenerator.Sources;

/// <summary>Runs a pinned AssetRipper release without its window, through the web server its own interface uses.</summary>
public sealed class AssetRipper(string executablePath)
{
    private const string Version = "2.0.0";
    private const string ArchiveUrl = $"https://github.com/AssetRipper/AssetRipper/releases/download/{Version}/AssetRipper_win_x64.zip";
    private const string ArchiveHash = "9a7ef0e7c5c3ea5b90b4e6d855e2d98d5f7ec8c3f9e26fccbc194c6a7b01baf7";
    private const string ExecutableName = "AssetRipper.GUI.Free.exe";
    private const string FinishedMessage = "Finished post-export";
    private const HttpStatusCode FinishedCommandStatus = HttpStatusCode.Found;
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan StartPollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>A settings update turns off every checkbox it doesn't mention, so the ones to keep on are listed too.</summary>
    private static readonly Dictionary<string, string> Settings = new()
    {
        ["ScriptContentLevel"] = "Level1",
        ["StreamingAssetsMode"] = "Extract",
        ["BundledAssetsExportMode"] = "DirectExport",
        ["AudioExportFormat"] = "Default",
        ["ImageExportFormat"] = "Png",
        ["LightmapTextureExportFormat"] = "Yaml",
        ["ScriptExportMode"] = "Hybrid",
        ["ScriptLanguageVersion"] = "AutoSafe",
        ["ShaderExportMode"] = "Yaml",
        ["SpriteExportMode"] = "Yaml",
        ["TextExportMode"] = "Parse",
        ["PreferOriginalTextureExtension"] = "true"
    };


    private readonly string _executablePath = executablePath;


    public static async Task<AssetRipper> Get(string toolsFolder)
    {
        string folder = Path.Combine(toolsFolder, $"AssetRipper-{Version}");
        string executablePath = Path.Combine(folder, ExecutableName);
        if (File.Exists(executablePath))
            return new AssetRipper(executablePath);

        Console.WriteLine($"Downloading AssetRipper {Version} from {ArchiveUrl}");
        using HttpClient client = new();
        byte[] archive = await client.GetByteArrayAsync(ArchiveUrl);
        string hash = Convert.ToHexStringLower(SHA256.HashData(archive));
        if (hash != ArchiveHash)
            throw new InvalidDataException($"The AssetRipper download isn't the expected file: its SHA-256 is {hash}, not {ArchiveHash}.");

        using ZipArchive files = new(new MemoryStream(archive));
        files.ExtractToDirectory(folder);
        return new AssetRipper(executablePath);
    }

    public async Task Export(string gameFolder, string outputFolder, string logPath)
    {
        int port = FreePort();
        ProcessStartInfo start = new(_executablePath, ["--headless", "--port", port.ToString(), "--log-path", logPath])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        using Process process = Process.Start(start);
        process.OutputDataReceived += static (_, _) => { };
        process.BeginOutputReadLine();
        try
        {
            using HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri($"http://127.0.0.1:{port}"),
                Timeout = Timeout.InfiniteTimeSpan
            };
            await WaitForServer(client, process);
            await Post(client, "/Settings/Update", Settings);
            await Post(client, "/LoadFolder", new() { ["Path"] = gameFolder });
            await Post(client, "/Export/UnityProject", new() { ["Path"] = outputFolder });
        }
        finally
        {
            process.Kill();
            await process.WaitForExitAsync();
        }

        if (!File.ReadLines(logPath).Any(line => line.Contains(FinishedMessage)))
            throw new InvalidOperationException($"AssetRipper didn't finish the export. Its log is {logPath}.");
    }


    private static async Task WaitForServer(HttpClient client, Process process)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                using HttpResponseMessage response = await client.GetAsync("/");
                return;
            }
            catch (HttpRequestException) when (!process.HasExited && waited.Elapsed < StartTimeout)
            {
                await Task.Delay(StartPollInterval);
            }
        }
    }

    private static async Task Post(HttpClient client, string path, Dictionary<string, string> form)
    {
        using HttpResponseMessage response = await client.PostAsync(path, new FormUrlEncodedContent(form));
        if (response.StatusCode != FinishedCommandStatus)
            throw new InvalidOperationException($"AssetRipper answered {path} with {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    private static int FreePort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}