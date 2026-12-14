using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DroidLens.Client.ViewModels;

namespace DroidLens.Client.Views.Controls;

// Static data for licenses ItemsControl — populated in PopulateLicenses().
public record ThirdPartyLicenseEntry(string Name, string Description, string License);

// Extracted from AboutPanel: app identity, core dependency links, and third-party licenses.
// Uses left-sidebar section navigation matching HelpContent (Overview / Components / Licenses).
public partial class AboutContent : UserControl
{
    // Mirrors AboutPanel's own _vm/DataContext pattern (see SettingsPanel.Attach) — this control
    // needs the same MainViewModel for its Loc[...] bindings.
    private MainViewModel? _vm;

    // Author identity, shown under the tagline. Plain constants (not localized —
    // a person's name/handle doesn't get translated).
    private const string AuthorName      = "Rafik Akhmedov";
    private const string AuthorGitHubTag = "Sfix0";
    private const string AuthorGitHubUrl = "https://github.com/Sfix0";

    private Dictionary<string, Button>? _navButtons;
    private Dictionary<string, Control>? _sectionPanels;

    public AboutContent()
    {
        InitializeComponent();
        AuthorNameLabel.Text = AuthorName;
        AuthorHandleLabel.Text = AuthorGitHubTag;
        PopulateLicenses();
    }

    // Called by AboutPanel before showing the About tab. Sets DataContext for Loc[...] bindings.
    public void Attach(MainViewModel vm)
    {
        if (_vm != vm)
        {
            _vm = vm;
            DataContext = _vm;
            ShowVersion();
        }

        PopulateLicenses();
    }

    // ── Section nav switcher (mirrors HelpContent) ────────────────────────────

    private void EnsureNavMaps()
    {
        if (_navButtons != null) return;

        _navButtons = new Dictionary<string, Button>
        {
            ["overview"]   = AboutNavOverview,
            ["components"] = AboutNavComponents,
            ["licenses"]   = AboutNavLicenses,
        };

        _sectionPanels = new Dictionary<string, Control>
        {
            ["overview"]   = AboutSecOverview,
            ["components"] = AboutSecComponents,
            ["licenses"]   = AboutSecLicenses,
        };
    }

    private void AboutSection_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        SetAboutSection(key);
        AboutScrollViewer.Offset = new Vector(0, 0);
    }

    private void SetAboutSection(string key)
    {
        EnsureNavMaps();

        foreach (var (id, btn) in _navButtons!)
            btn.Classes.Set("active", id == key);

        foreach (var (id, panel) in _sectionPanels!)
            panel.IsVisible = id == key;
    }

    // ── App identity ──────────────────────────────────────────────────────────

    private void ShowVersion()
    {
        var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        VersionLabel.Text = version is null ? string.Empty : $"v{version.Major}.{version.Minor}.{version.Build}";
    }

    private void AuthorLink_Click(object? sender, RoutedEventArgs e)
        => OpenUrl(AuthorGitHubUrl);

    private void GitHubLink_Click(object? sender, RoutedEventArgs e)
        => OpenUrl("https://github.com/Sfix0/DroidLens");

    private void DownloadAppLink_Click(object? sender, RoutedEventArgs e)
        => OpenUrl("https://github.com/Sfix0/DroidLens/releases");

    private void CoreComponentLink_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string url }) OpenUrl(url);
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch
        {
            // Best-effort: ignore failures.
        }
    }

    // ── Third-party licenses ─────────────────────────────────────────────────
    // Compact list excludes Core dependencies (FFmpeg/softcam/ADB) to avoid duplicates.
    // Sdcb.FFmpeg is listed separately as LGPL-3.0 binding. Full list in THIRD_PARTY_LICENSES.md.
    private void PopulateLicenses()
    {
        string Loc(string key, string fallback)
            => _vm is not null ? _vm.Loc[key] : fallback;

        var entries = new List<ThirdPartyLicenseEntry>
        {
            new("Sdcb.FFmpeg",                   Loc("about.lic_sdcb_ffmpeg",    ".NET wrapper for real-time FFmpeg video decoding"), "LGPL-3.0"),
            new("Base Classes (DirectShow, MS)", Loc("about.lic_directshow",     "Windows DirectShow base filter classes"),              "MIT"),
            new("Makaretu.Dns.Multicast.New",    Loc("about.lic_mdns",           "Automatic Wi-Fi device discovery via mDNS"),           "MIT"),
            new("Avalonia UI",                   Loc("about.lic_avalonia",       "Cross-platform .NET UI framework"),                    "MIT"),
            new("Material.Icons.Avalonia",       Loc("about.lic_material_icons", "Vector UI icon pack for Avalonia"),                    "MIT"),
        };

        LicensesList.ItemsSource = entries;
    }
}
