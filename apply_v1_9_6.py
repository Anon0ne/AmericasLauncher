#!/usr/bin/env python3
"""
Applies the v1.9.6 changes to the AmericasLauncher repository.

Put this file, MainWindow.OneClick.cs and v1.9.6.md in the repository root (next to README.md) and run:

    python apply_v1_9_6.py

Every edit must match exactly once, otherwise the script stops and writes nothing for that file.
Line endings (LF / CRLF) and a UTF-8 BOM are kept.
"""
import re
import shutil
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
SRC = HERE / "src" / "AmericasLauncher"


def load(path):
    raw = path.read_bytes()
    bom = raw.startswith(b"\xef\xbb\xbf")
    text = raw.decode("utf-8-sig")
    crlf = "\r\n" in text
    return text.replace("\r\n", "\n"), crlf, bom


def save(path, text, crlf, bom):
    if crlf:
        text = text.replace("\n", "\r\n")
    data = text.encode("utf-8")
    if bom:
        data = b"\xef\xbb\xbf" + data
    path.write_bytes(data)


def once(text, old, new, label):
    n = text.count(old)
    if n != 1:
        sys.exit(f"[!] {label}: expected 1 match, found {n}. Nothing was written for this file.")
    return text.replace(old, new)


def once_re(text, pattern, repl, label):
    matches = list(re.finditer(pattern, text, re.DOTALL))
    if len(matches) != 1:
        sys.exit(f"[!] {label}: expected 1 match, found {len(matches)}. Nothing was written for this file.")
    m = matches[0]
    return text[: m.start()] + repl(m) + text[m.end():]


# ------------------------------------------------------------------------------------------------ AppConfig.cs
def patch_appconfig():
    p = SRC / "Models" / "AppConfig.cs"
    t, crlf, bom = load(p)
    if "OneClickRunnerId" in t:
        print("AppConfig.cs: already patched")
        return
    t = once(
        t,
        '    public string GameFolder { get; set; } = "";',
        '    /// <summary>1-Click-Play: the runner chosen in the setup ("" = no setup yet).</summary>\n'
        '    public string OneClickRunnerId { get; set; } = "";\n\n'
        '    /// <summary>Custom runner id -> the name the user gave it (the default name when missing).</summary>\n'
        '    public Dictionary<string, string> CustomNames { get; set; } = new();\n\n'
        '    public string GameFolder { get; set; } = "";',
        "AppConfig",
    )
    save(p, t, crlf, bom)
    print("AppConfig.cs: ok")


# ------------------------------------------------------------------------------------------------ RunnerProfile.cs
def patch_profile():
    p = SRC / "Models" / "RunnerProfile.cs"
    t, crlf, bom = load(p)
    if "private string _name" in t:
        print("RunnerProfile.cs: already patched")
        return
    t = once(
        t,
        '    [JsonPropertyName("id")] public string Id { get; set; } = "";\n'
        '    [JsonPropertyName("name")] public string Name { get; set; } = "";',
        '    [JsonPropertyName("id")] public string Id { get; set; } = "";\n\n'
        '    private string _name = "";\n\n'
        '    /// <summary>Raises PropertyChanged so a renamed custom runner updates on its card at once.</summary>\n'
        '    [JsonPropertyName("name")]\n'
        '    public string Name\n'
        '    {\n'
        '        get => _name;\n'
        '        set\n'
        '        {\n'
        '            if (_name == value) return;\n'
        '            _name = value ?? "";\n'
        '            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));\n'
        '        }\n'
        '    }',
        "RunnerProfile",
    )
    save(p, t, crlf, bom)
    print("RunnerProfile.cs: ok")


# ------------------------------------------------------------------------------------------------ MainWindow.xaml.cs
def patch_code_behind():
    p = SRC / "MainWindow.xaml.cs"
    t, crlf, bom = load(p)
    if "UpdateOneClickState" in t:
        print("MainWindow.xaml.cs: already patched")
        return
    t = once(t, "_launchStore = LaunchOptionsStore.Load();",
             "ApplyCustomNames();\n        _launchStore = LaunchOptionsStore.Load();", "ctor: custom names")
    t = once(t, "Loaded += async (_, _) => await CheckAllRunnersHealthAsync();",
             "Loaded += async (_, _) => await CheckAllRunnersHealthAsync();\n        UpdateOneClickState();", "ctor: one-click state")
    t = once(t, "Progress.IsIndeterminate = busy;",
             "Progress.IsIndeterminate = busy;\n        UpdateOneClickState();", "SetBusy")
    t = once(t, "Progress.IsIndeterminate = active;",
             "Progress.IsIndeterminate = active;\n        UpdateOneClickState();", "SetLaunchUi")
    t = once(t, "NvidiaStopButton.IsEnabled = _nvidiaRunning;",
             "NvidiaStopButton.IsEnabled = _nvidiaRunning;\n        UpdateOneClickState();", "UpdateNvidiaState")
    t = once(t, "private async void NvidiaInstall_Click(object sender, RoutedEventArgs e)",
             "private void NvidiaInstall_Click(object sender, RoutedEventArgs e) => _ = NvidiaInstallAsync();\n\n"
             "    private async Task NvidiaInstallAsync()", "NvidiaInstall")
    t = once(t, "var requested = _launchOptionsTarget;",
             "var requested = _launchOptionsTarget;\n"
             "        if (requested != null && !installed.Any(p => p.Id == requested.Id)) installed.Add(requested);   // the 1-Click-Play setup pop-up can show a runner that is not built yet",
             "LoadLaunchOptionsEditor")
    t = once(t, "if (HomeNavButton.IsChecked == true) LoadReleaseNotes();",
             "if (HomeNavButton.IsChecked == true) { LoadReleaseNotes(); UpdateOneClickState(); }", "Nav_Checked")
    save(p, t, crlf, bom)
    print("MainWindow.xaml.cs: ok")


# ------------------------------------------------------------------------------------------------ MainWindow.xaml
PENCIL_STYLE = '''<!-- Small pencil on a custom runner card (renames it); only the three custom runners show it -->
        <Style x:Key="CardPencilButton" TargetType="Button">
            <Setter Property="Foreground" Value="#94A3B8"/>
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Width" Value="20"/>
            <Setter Property="Height" Value="20"/>
            <Setter Property="Margin" Value="4,0,0,0"/>
            <Setter Property="VerticalAlignment" Value="Center"/>
            <Setter Property="Visibility" Value="Collapsed"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <Border x:Name="Bd" Background="Transparent" CornerRadius="6">
                            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#1E40AF"/>
                                <Setter Property="Foreground" Value="#FFFFFF"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
            <Style.Triggers>
                <DataTrigger Binding="{Binding Id}" Value="custom"><Setter Property="Visibility" Value="Visible"/></DataTrigger>
                <DataTrigger Binding="{Binding Id}" Value="custom2"><Setter Property="Visibility" Value="Visible"/></DataTrigger>
                <DataTrigger Binding="{Binding Id}" Value="custom3"><Setter Property="Visibility" Value="Visible"/></DataTrigger>
            </Style.Triggers>
        </Style>

        '''

CARD_NAME = '''<DockPanel LastChildFill="True">
                                                <Button DockPanel.Dock="Right"
                                                        Style="{StaticResource CardPencilButton}"
                                                        Tag="{Binding}"
                                                        ToolTip="Rename this runner"
                                                        AutomationProperties.Name="Rename runner"
                                                        Click="RenameRunner_Click">
                                                    <TextBlock Text="&#xE70F;" FontFamily="Segoe MDL2 Assets" FontSize="11"/>
                                                </Button>
                                                <TextBlock Text="{Binding Name}"
                                                           FontSize="12.5"
                                                           FontWeight="Bold"
                                                           Foreground="#F8FAFC"
                                                           TextTrimming="CharacterEllipsis"/>
                                            </DockPanel>'''

SOON_ITEMS = '''<!-- Coming soon: not clickable yet -->
                        <RadioButton x:Name="SaveNavButton" GroupName="Nav" IsEnabled="False" Opacity="0.55" Cursor="Arrow"
                                     Style="{StaticResource NavRadioStyle}">
                            <StackPanel Orientation="Horizontal">
                                <TextBlock Text="💾" Margin="0,0,10,0" VerticalAlignment="Center"/>
                                <TextBlock Text="Save" VerticalAlignment="Center"/>
                                <TextBlock Text="soon" Margin="8,2,0,0" FontSize="11" FontStyle="Italic" Foreground="#EAB308" VerticalAlignment="Center"/>
                            </StackPanel>
                        </RadioButton>
                        <RadioButton x:Name="ModsNavButton" GroupName="Nav" IsEnabled="False" Opacity="0.55" Cursor="Arrow"
                                     Style="{StaticResource NavRadioStyle}">
                            <StackPanel Orientation="Horizontal">
                                <TextBlock Text="🧩" Margin="0,0,10,0" VerticalAlignment="Center"/>
                                <TextBlock Text="Mods" VerticalAlignment="Center"/>
                                <TextBlock Text="soon" Margin="8,2,0,0" FontSize="11" FontStyle="Italic" Foreground="#EAB308" VerticalAlignment="Center"/>
                            </StackPanel>
                        </RadioButton>
                    '''

ONE_CLICK_CARD = '''<!-- 1-Click-Play -->
                        <Border Background="#212838" BorderBrush="#2E3A52" BorderThickness="1" CornerRadius="12" Padding="20,16" Margin="0,0,0,16">
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="*"/>
                                    <ColumnDefinition Width="Auto"/>
                                </Grid.ColumnDefinitions>
                                <Grid.RowDefinitions>
                                    <RowDefinition Height="Auto"/>
                                    <RowDefinition Height="Auto"/>
                                    <RowDefinition Height="Auto"/>
                                </Grid.RowDefinitions>

                                <StackPanel Grid.Row="0" Grid.Column="0">
                                    <TextBlock Text="1-Click-Play" FontSize="20" FontWeight="Bold" Foreground="#F8FAFC"/>
                                    <TextBlock x:Name="OneClickSummaryText" FontSize="12.5" Foreground="#94A3B8" TextWrapping="Wrap" Margin="0,4,0,0"/>
                                </StackPanel>

                                <Button x:Name="OneClickGearButton" Grid.Row="0" Grid.Column="1"
                                        Style="{StaticResource SecondaryButton}" Width="36" Height="36" Padding="0"
                                        VerticalAlignment="Top" ToolTip="1-Click-Play settings"
                                        AutomationProperties.Name="1-Click-Play settings"
                                        Click="OneClickGear_Click">
                                    <TextBlock Text="&#xE713;" FontFamily="Segoe MDL2 Assets" FontSize="15"/>
                                </Button>
                                <Popup x:Name="OneClickMenu" Grid.Row="0" Grid.Column="1"
                                       PlacementTarget="{Binding ElementName=OneClickGearButton}" Placement="Left"
                                       StaysOpen="False" AllowsTransparency="True" PopupAnimation="Fade">
                                    <Border Background="#141923" BorderBrush="#2F3B52" BorderThickness="1" CornerRadius="10" Padding="8" Margin="0,0,6,0">
                                        <StackPanel MinWidth="190">
                                            <Button x:Name="OneClickChangeSettingsButton" Style="{StaticResource SecondaryButton}"
                                                    Content="Change Settings" Margin="0,0,0,6" Click="OneClickChangeSettings_Click"/>
                                            <Button x:Name="OneClickNewSetupButton" Style="{StaticResource SecondaryButton}"
                                                    Content="New Setup" Margin="0,0,0,6" Click="OneClickNewSetup_Click"/>
                                            <Button x:Name="OneClickDeleteSetupButton" Style="{StaticResource PatriotRedButton}"
                                                    Content="Delete Setup" Click="OneClickDeleteSetup_Click"/>
                                        </StackPanel>
                                    </Border>
                                </Popup>

                                <TextBlock x:Name="OneClickStatusText" Grid.Row="1" Grid.ColumnSpan="2" Margin="0,12,0,0"
                                           FontSize="12.5" Foreground="#94A3B8" TextWrapping="Wrap"/>

                                <WrapPanel Grid.Row="2" Grid.ColumnSpan="2" Margin="0,14,0,0">
                                    <Button x:Name="OneClickUpdateButton" Style="{StaticResource PatriotBlueButton}" Content="Check Update"
                                            Margin="0,0,10,0" MinWidth="140" Click="OneClickUpdate_Click"/>
                                    <Button x:Name="OneClickBuildButton" Style="{StaticResource PatriotBlueButton}" Content="Build"
                                            Margin="0,0,10,0" MinWidth="110" Click="OneClickBuild_Click"/>
                                    <Button x:Name="OneClickPlayButton" Style="{StaticResource PatriotRedButton}" Content="▶  Play"
                                            Margin="0,0,10,0" MinWidth="110" Click="OneClickPlay_Click"/>
                                    <Button x:Name="OneClickSetupButton" Style="{StaticResource SecondaryButton}" Content="Set up now"
                                            Margin="0,0,10,0" Click="OneClickSetup_Click"/>
                                </WrapPanel>
                            </Grid>
                        </Border>

                        '''

OVERLAY = '''<!-- Pop-up for the 1-Click-Play setup, Change Settings and Rename: the settings panels are moved in here while it is open -->
        <Grid x:Name="SetupOverlay"
              Grid.Row="2"
              Panel.ZIndex="200"
              Visibility="Collapsed"
              Background="#B3000000"
              KeyDown="SetupOverlay_KeyDown">
            <Border x:Name="SetupCard"
                    Background="#191E29" BorderBrush="#2E3A52" BorderThickness="1" CornerRadius="12"
                    MinWidth="520" MaxWidth="860" Margin="30"
                    VerticalAlignment="Center" HorizontalAlignment="Center">
                <Grid>
                    <Grid.RowDefinitions>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="*"/>
                        <RowDefinition Height="Auto"/>
                    </Grid.RowDefinitions>

                    <Border Grid.Row="0" Background="#141822" BorderBrush="#252E42" BorderThickness="0,0,0,1"
                            CornerRadius="12,12,0,0" Padding="20,14,12,14">
                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width="*"/>
                                <ColumnDefinition Width="Auto"/>
                            </Grid.ColumnDefinitions>
                            <StackPanel Grid.Column="0">
                                <TextBlock x:Name="SetupTitleText" FontSize="18" FontWeight="Bold" Foreground="#F8FAFC"/>
                                <TextBlock x:Name="SetupSubtitleText" FontSize="12" Foreground="#94A3B8" TextWrapping="Wrap" Margin="0,2,0,0"/>
                            </StackPanel>
                            <Button Grid.Column="1" Style="{StaticResource CaptionButtonStyle}" Width="32" Height="32"
                                    VerticalAlignment="Top" ToolTip="Close" Click="SetupCancel_Click">
                                <Path Stroke="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}"
                                      StrokeThickness="1.3" Data="M0,0 L9,9 M9,0 L0,9" Width="10" Height="10"
                                      VerticalAlignment="Center" HorizontalAlignment="Center"/>
                            </Button>
                        </Grid>
                    </Border>

                    <ScrollViewer Grid.Row="1" VerticalScrollBarVisibility="Auto">
                        <ContentControl x:Name="SetupContentHost" Margin="20,16" Focusable="False" IsTabStop="False"/>
                    </ScrollViewer>

                    <Border Grid.Row="2" BorderBrush="#252E42" BorderThickness="0,1,0,0" Padding="20,12">
                        <StackPanel Orientation="Horizontal" HorizontalAlignment="Right">
                            <Button x:Name="SetupCancelButton" Style="{StaticResource SecondaryButton}" Content="Cancel"
                                    Margin="0,0,10,0" Click="SetupCancel_Click"/>
                            <Button x:Name="SetupSaveButton" Style="{StaticResource PatriotBlueButton}" Content="Save"
                                    Click="SetupSave_Click"/>
                        </StackPanel>
                    </Border>
                </Grid>
            </Border>
        </Grid>

        '''


def patch_xaml():
    p = SRC / "MainWindow.xaml"
    t, crlf, bom = load(p)
    if "OneClickPlayButton" in t:
        print("MainWindow.xaml: already patched")
        return

    # all sidebar radio buttons in one group (they now live in two panels)
    for name in ("HomeNavButton", "LaunchNavButton", "NvidiaNavButton",
                 "PortStatusNavButton", "RunnersNavButton", "SettingsNavButton"):
        t = once(t, f'x:Name="{name}"', f'x:Name="{name}" GroupName="Nav"', f"GroupName {name}")

    # pencil style
    marker = "<!-- A name or value box in a Launch Options row; red border when the row cannot be saved -->"
    t = once(t, marker, PENCIL_STYLE + marker, "pencil style")

    # pencil next to the name on the runner cards
    t = once_re(
        t,
        r'<TextBlock Text="\{Binding Name\}"\s+FontSize="12\.5"\s+FontWeight="Bold"\s+Foreground="#F8FAFC"\s+TextTrimming="CharacterEllipsis"/>',
        lambda m: CARD_NAME,
        "card name",
    )

    # sidebar: Save / Mods (soon) under Launch, Port Status / Runners / Settings at the bottom
    def sidebar(m):
        block = m.group(1)
        return (
            SOON_ITEMS
            + "</StackPanel>\n\n"
            + "                    <!-- Bottom navigation: Port Status, Runners, Settings (lowest), above the version and the questions link -->\n"
            + '                    <StackPanel Grid.Row="3" VerticalAlignment="Bottom">\n'
            + "                        " + block + "\n"
            + "                    </StackPanel>\n\n"
            + "                    <!-- Simple Launcher Version"
        )

    t = once_re(
        t,
        r"(<!-- Port Status -->.*</RadioButton>)\s*</StackPanel>\s*<!-- Simple Launcher Version",
        sidebar,
        "sidebar",
    )

    # Home: 1-Click-Play above Release Notes
    t = once_re(
        t,
        r'(<Border Background="#212838" BorderBrush="#2E3A52" BorderThickness="1" CornerRadius="12" Padding="14,8">\s*<Expander x:Name="ReleaseNotesExpander")',
        lambda m: ONE_CLICK_CARD + m.group(1),
        "home card",
    )

    # pop-up overlay (last child of the root grid, above everything)
    marker = "<!-- Release Notes Toast -->"
    t = once(t, marker, OVERLAY + marker, "overlay")

    save(p, t, crlf, bom)
    print("MainWindow.xaml: ok")


def patch_csproj():
    p = SRC / "AmericasLauncher.csproj"
    t, crlf, bom = load(p)
    if "<Version>1.9.6</Version>" in t:
        print("csproj: already 1.9.6")
        return
    t = once(t, "<Version>1.9.5</Version>", "<Version>1.9.6</Version>", "csproj version")
    save(p, t, crlf, bom)
    print("csproj: ok")


def copy_new_files():
    for name, target in (("MainWindow.OneClick.cs", SRC / "MainWindow.OneClick.cs"),
                         ("v1.9.6.md", HERE / "release-notes" / "v1.9.6.md")):
        source = HERE / name
        if not source.exists():
            sys.exit(f"[!] {name} is missing next to this script.")
        target.parent.mkdir(parents=True, exist_ok=True)
        if source.resolve() != target.resolve():
            shutil.copyfile(source, target)
        print(f"{name}: copied to {target.relative_to(HERE)}")


if __name__ == "__main__":
    if not (SRC / "MainWindow.xaml").exists():
        sys.exit("[!] Run this from the repository root (the folder that contains src\\AmericasLauncher).")
    patch_appconfig()
    patch_profile()
    patch_code_behind()
    patch_xaml()
    patch_csproj()
    copy_new_files()
    print("\nDone. Build with: dotnet build src/AmericasLauncher/AmericasLauncher.csproj -c Release")
