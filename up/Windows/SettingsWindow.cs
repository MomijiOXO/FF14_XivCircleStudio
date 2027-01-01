using Dalamud.Interface.Windowing;
using Dalamud.Bindings.ImGui;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using XivMediaPlayer.Localization;

namespace XivMediaPlayer.Windows
{
    internal class SettingsWindow : Window
    {
        private Plugin _plugin;
        private Action _onVolumeFix;
        private string _diagnosticUserNote = string.Empty;
        private DateTime _lastDiagnosticEligibilityRefreshUtc = DateTime.MinValue;

        public SettingsWindow(Plugin plugin, Action onVolumeFix = null) :
          base("同看 · 播放器设置###XivCircleSettingsWindow", ImGuiWindowFlags.NoCollapse, false)
        {
            _plugin = plugin;
            _onVolumeFix = onVolumeFix;
            Size = new Vector2(440, 520);
            SizeCondition = ImGuiCond.FirstUseEver;
        }

        private string Localize(string text) => _plugin.Translate(text);

        public override void Draw()
        {
            WindowName = Localize("同看 · 播放器设置###XivCircleSettingsWindow");
            _ = _plugin.TranslationRevision;

            if (ImGui.BeginTabBar("MediaPlayerSettingsTabs"))
            {
                if (ImGui.BeginTabItem(Localize("General")))
                {
                    DrawGeneralTab();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem(Localize("Display")))
                {
                    DrawDisplayTab();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem(Localize("Outdoor")))
                {
                    DrawOutdoorTab();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem(Localize("Sources")))
                {
                    DrawSourcesTab();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem(Localize("Advanced")))
                {
                    DrawAdvancedTab();
                    ImGui.EndTabItem();
                }
                ImGui.EndTabBar();
            }

            ImGui.Spacing();
            ImGui.Separator();
            DrawAboutSection();
        }

        private void DrawGeneralTab()
        {
            ImGui.TextColored(new Vector4(0.7f, 0.9f, 1.0f, 1.0f), Localize("Audio"));
            ImGui.Separator();

            var sound = _plugin.Config.Circle.Sound;
            bool unified = sound.Unified;
            if (ImGui.Checkbox("统一屏幕声音", ref unified))
            {
                sound.Unified = unified;
                _plugin.Config.Save();
            }
            if (!unified)
                ImGui.TextWrapped("在各屏幕底部点音量条调节，点喇叭静音或恢复。只影响自己。同一视频共用一个播放器，按最高音量播放。");

            float volume = _plugin.Config.LivestreamVolume;
            bool saveVolume=false;
            if (FineTune.Number(Localize("Stream Volume"), ref volume, 0f, 0f, 3f, "%.2f", 0.01f, ref saveVolume))
            {
                _plugin.Config.LivestreamVolume = volume;
                if (_plugin.MediaManager != null)
                {
                    _plugin.MediaManager.LiveStreamVolume = volume;
                }
                _plugin.Config.Save();
            }

            if (_onVolumeFix != null && ImGui.Button(Localize("Fix Game Volume")))
            {
                _onVolumeFix.Invoke();
            }

            bool muteMusic = _plugin.Config.MuteGameMusic;
            if (ImGui.Checkbox("播放时自动静音游戏背景音乐（影响整个游戏）", ref muteMusic))
            {
                _plugin.Config.MuteGameMusic = muteMusic;
                if (!muteMusic) _plugin.RestoreBgm();
                _plugin.Config.Save();
            }
            bool spatialAudio = _plugin.Config.SpatialAudioEnabled;
            if (ImGui.Checkbox(Localize("Enable 3D Spatial Audio"), ref spatialAudio))
            {
                _plugin.Config.SpatialAudioEnabled = spatialAudio;
                _plugin.Config.Save();
                _plugin.DoRefreshCurrentMedia();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Localize("Dynamically pans audio to simulate physical TV locations. If you experience A/V sync issues, disable this."));
            }

            bool desktopAudioVisuals = _plugin.Config.DesktopAudioVisualsEnabled;
            if (ImGui.Checkbox(Localize("Desktop audio for visual effects"), ref desktopAudioVisuals))
            {
                _plugin.Config.DesktopAudioVisualsEnabled = desktopAudioVisuals;
                _plugin.Config.Save();
                _plugin.MediaManager?.SetDesktopAudioVisualsEnabled(desktopAudioVisuals);
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Localize("Listen to your default Windows playback device so Audio Pulse/Spectrum effects react to whatever is playing on your PC, even when spatial audio is off."));
            }

            ImGui.Spacing();
            ImGui.TextColored(new Vector4(0.7f, 0.9f, 1.0f, 1.0f), Localize("Playback"));
            ImGui.Separator();

            bool defaultOpen = _plugin.Config.DefaultVideoOpen == 0;
            if (ImGui.Checkbox(Localize("Open video window by default when stream starts"), ref defaultOpen))
            {
                _plugin.Config.DefaultVideoOpen = defaultOpen ? 0 : 1;
                _plugin.Config.Save();
            }

            bool autoResume = _plugin.Config.AutoResumeMedia;
            if (ImGui.Checkbox(Localize("Auto-resume media when entering locations"), ref autoResume))
            {
                _plugin.Config.AutoResumeMedia = autoResume;
                _plugin.Config.Save();
            }

            int seekIncrement = _plugin.Config.SeekIncrementSeconds;
            if (FineTune.Integer(Localize("Seek Increment (seconds)"), ref seekIncrement, 1, 60, out _, out _))
            {
                _plugin.Config.SeekIncrementSeconds = seekIncrement;
                _plugin.Config.Save();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Localize("How many seconds the << and >> buttons skip."));
            }

            ImGui.Spacing();
            if (ImGui.Button(Localize("Clear Watch History")))
            {
                _plugin.Config.WatchHistory.Clear();
                _plugin.Config.Save();
                _plugin.PrintChat("[Media Player] Watch history cleared.");
            }
        }

        private void DrawDisplayTab()
        {
            ImGui.TextColored(new Vector4(0.7f, 0.9f, 1.0f, 1.0f), Localize("Rendering"));
            ImGui.Separator();

            bool tvGlow = _plugin.Config.TvGlowEnabled;
            if (ImGui.Checkbox(Localize("Enable TV Glow (Ambient Lighting)"), ref tvGlow))
            {
                _plugin.Config.TvGlowEnabled = tvGlow;
                _plugin.Config.Save();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Localize("Enables the realistic ambient light that shines on the walls around the TV."));
            }

            bool uiCulling = _plugin.Config.EnableUiCulling;
            if (ImGui.Checkbox(Localize("Enable UI Culling"), ref uiCulling))
            {
                _plugin.Config.EnableUiCulling = uiCulling;
                _plugin.Config.Save();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Localize("When enabled, the TV will render underneath the games user interface. Disable as a last resort to Reshade ruining the UI buffer."));
            }

            bool strictMasking = _plugin.Config.UIBlendThreshold > 0.5f;
            if (ImGui.Checkbox(Localize("Strict UI Masking (AMD Fix / Invisible Drop Shadows)"), ref strictMasking))
            {
                _plugin.Config.UIBlendThreshold = strictMasking ? (171.0f / 255.0f) : 0.0f;
                _plugin.Config.Save();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Localize("Enable this if you have an AMD card and notice that the TV does not render. UI dropshadows are lost."));
            }

            bool disableUiBlock = _plugin.Config.DisableUIBlockDetection;
            if (ImGui.Checkbox(Localize("Disable UI Block Detection"), ref disableUiBlock))
            {
                _plugin.Config.DisableUIBlockDetection = disableUiBlock;
                _plugin.Config.Save();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Localize("Allows clicking the TV even if the game UI overlaps it. Useful if your visual mods heavily interfere with UI mask detection."));
            }

            bool enableWanderersCampfireFix = _plugin.Config.EnableWanderersCampfireFix;
            if (ImGui.Checkbox(Localize("Enable Wanderer's Campfire Fix (For Modded Campfires)"), ref enableWanderersCampfireFix))
            {
                _plugin.Config.EnableWanderersCampfireFix = enableWanderersCampfireFix;
                _plugin.Config.Save();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Localize("Enable this if you use modded skybox mods that replace Wanderer's Campfire."));
            }
        }

        private void DrawOutdoorTab()
        {
            ImGui.TextColored(new Vector4(0.7f, 0.9f, 1.0f, 1.0f), Localize("Public Screens"));
            ImGui.Separator();

            bool enableOutdoor = _plugin.Config.EnableOutdoorPublicScreens;
            if (ImGui.Checkbox(Localize("Enable Public Outdoor Screens"), ref enableOutdoor))
            {
                _plugin.Config.EnableOutdoorPublicScreens = enableOutdoor;
                _plugin.Config.Save();
                _plugin.HandleOutdoorSettingToggled();
            }


            ImGui.Spacing();
            bool showGrid = _plugin.Config.ShowOutdoorGridDebug;
            if (ImGui.Checkbox(Localize("Show Outdoor Grid Overlay (Debug)"), ref showGrid))
            {
                _plugin.Config.ShowOutdoorGridDebug = showGrid;
                _plugin.Config.Save();
            }
        }

        private void DrawSourcesTab()
        {
            ImGui.TextColored(new Vector4(0.7f, 0.9f, 1.0f, 1.0f), Localize("yt-dlp"));
            ImGui.Separator();

            string[] qualityLabels = new string[] { "360p", "480p", "720p", "1080p", Localize("Best") };
            int[] qualityValues = new int[] { 360, 480, 720, 1080, 0 };
            int currentQualityIdx = Array.IndexOf(qualityValues, _plugin.Config.PreferredQuality);
            if (currentQualityIdx < 0) currentQualityIdx = 2;
            if (ImGui.Combo(Localize("Preferred Quality"), ref currentQualityIdx, qualityLabels, qualityLabels.Length))
            {
                _plugin.Config.PreferredQuality = qualityValues[currentQualityIdx];
                _plugin.Config.Save();
            }

            bool followProxy = _plugin.Config.FollowSystemProxy;
            if (ImGui.Checkbox("跟随 Windows 系统代理", ref followProxy))
            {
                _plugin.Config.FollowSystemProxy = followProxy;
                if (_plugin.YtDlpManager != null) _plugin.YtDlpManager.FollowSystemProxy = followProxy;
                _plugin.Config.Save();
            }
            ImGui.TextWrapped("用于网页解析和同看 Iwara 单文件播放。支持 Clash 系统 HTTP 代理，关闭后沿用原有网络设置。");

            ImGui.Spacing();
            ImGui.TextColored(new Vector4(0.5f, 0.5f, 0.5f, 1f),
              Localize("yt-dlp is automatically downloaded and updated."));

            var tools = _plugin.YtDlpManager;
            if (tools != null)
            {
                ImGui.TextUnformatted("依赖目录：" + _plugin.PlaybackDirectory);
                if (ImGui.SmallButton("复制依赖目录")) ImGui.SetClipboardText(_plugin.PlaybackDirectory);
                if (tools.DownloadingBinary) ImGui.TextDisabled("正在下载 yt-dlp…");
                else if (!tools.IsAvailable() && ImGui.Button("重新下载 yt-dlp"))
                    _ = Task.Run(async () => await tools.EnsureAvailableAsync());
                else if (tools.IsAvailable()) ImGui.TextDisabled("yt-dlp 已就绪");
            }
            ImGui.Spacing();
            if(ImGui.CollapsingHeader(Localize("YouTube helper")))
            {
                bool sabrProxy = _plugin.Config.EnableSabrProxy;
                if (ImGui.Checkbox(Localize("YouTube SABR mode (recommended for videos)"), ref sabrProxy))
                {
                    _plugin.Config.EnableSabrProxy = sabrProxy;
                    if (_plugin.YtDlpManager != null)
                    {
                        _plugin.YtDlpManager.EnableSabrProxy = sabrProxy;
                        if (sabrProxy)
                        {
                            _ = Task.Run(async () => await _plugin.YtDlpManager.EnsureAvailableAsync());
                        }
                    }
                    _plugin.Config.Save();
                }
                ImGui.TextWrapped("点播会先在本地缓冲以便拖动进度。部分 YouTube 视频需要登录。");

                DrawYouTubeHelperSection();
                if (_plugin.YtDlpManager != null && !_plugin.YtDlpManager.HasCookiesFile)
                {
                    ImGui.Spacing();
                    ImGui.TextColored(new Vector4(1f, 0.3f, 0.3f, 1f), Localize("Warning: No cookies.txt found!"));
                    ImGui.TextWrapped("如需登录 YouTube，请把自己的 cookies.txt 放在上方依赖目录。请勿分享此文件。");
                }
            }
            ImGui.Spacing();
            if(ImGui.CollapsingHeader("B站辅助工具"))_plugin.Circle?.DrawBiliTools();
        }

        private void DrawYouTubeHelperSection()
        {
            if (!_plugin.Config.EnableSabrProxy || _plugin.YtDlpManager == null)
            {
                return;
            }

            ImGui.Spacing();

            ImGui.Separator();

            var yt = _plugin.YtDlpManager;
            if (yt.IsPoTokenServerReady)
            {
                ImGui.TextColored(new Vector4(0.4f, 1f, 0.4f, 1f), Localize("Status: Ready"));
            }
            else
            {
                ImGui.TextColored(new Vector4(1f, 0.7f, 0.3f, 1f), Localize("Status: Setup needed"));
                ImGui.TextWrapped(
                  Localize("If a Windows popup asked about internet access and you clicked Block or No, use the button below. No game restart required."));
            }

            if (yt.IsYouTubeSetupRunning)
            {
                ImGui.Spacing();
                ImGui.TextWrapped(Localize("正在设置，可能需要一到两分钟。若 Windows 提示是否允许联网，请选择允许。"));
            }
            else if (ImGui.Button(Localize("Fix YouTube setup")))
            {
                _plugin.RetryYouTubeSetup();
            }
        }

        private void DrawAdvancedTab()
        {
            ImGui.TextColored(new Vector4(0.7f, 0.9f, 1.0f, 1.0f), Localize("Debug"));
            ImGui.Separator();

            unsafe
            {
                var housingMgr = FFXIVClientStructs.FFXIV.Client.Game.HousingManager.Instance();
                if (housingMgr != null && !housingMgr->IsInside() && housingMgr->GetCurrentPlot() >= 0 && housingMgr->GetCurrentWard() >= 0)
                {
                    ImGui.TextColored(new Vector4(0.4f, 1f, 0.4f, 1f), string.Format(Localize("You are standing in Plot {0}"), housingMgr->GetCurrentPlot() + 1));
                }
            }

            string locationKey = _plugin.LocationKey;
            ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.7f, 1f), Localize("Placement Key:"));
            ImGui.SameLine();
            ImGui.Text(locationKey ?? Localize("Unknown"));
            if (locationKey != null)
            {
                ImGui.SameLine();
                if (ImGui.Button(Localize("Copy##copyloc")))
                {
                    ImGui.SetClipboardText(locationKey);
                }
            }

            if (_plugin.CurrentTvPlacement != null)
            {
                ImGui.TextColored(new Vector4(0.4f, 1f, 0.4f, 1f), Localize("Synced TV Key:"));
                ImGui.SameLine();
                ImGui.Text(_plugin.CurrentTvPlacement.LocationKey);
                ImGui.SameLine();
                if (ImGui.Button(Localize("Copy##copysyncloc")))
                {
                    ImGui.SetClipboardText(_plugin.CurrentTvPlacement.LocationKey);
                }
            }

            bool verboseChat = _plugin.Config.VerboseChatLogging;
            if (ImGui.Checkbox(Localize("Enable Verbose Chat Logging"), ref verboseChat))
            {
                _plugin.Config.VerboseChatLogging = verboseChat;
                _plugin.Config.Save();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Localize("Shows playback progress in chat (now playing, loading, queue, etc.). Normally the TV screen shows this instead."));
            }

            ImGui.Spacing();
            ImGui.TextColored(new Vector4(0.7f, 0.9f, 1.0f, 1.0f), Localize("Server Sync"));
            ImGui.Separator();

            _plugin.Circle?.DrawServerAddress();
            if(ImGui.Button("打开同看控制台")) _plugin.Circle.Show();
        }

        private void DrawAboutSection()
        {
            ImGui.TextColored(new Vector4(0.7f, 0.9f, 1.0f, 1.0f), Localize("Help & Support"));
            ImGui.Separator();

            if (ImGui.Button(Localize("Tutorial Video (How to Place TVs)")))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "https://youtu.be/RyvphbJxf5s",
                        UseShellExecute = true
                    });
                }
                catch { }
            }


            ImGui.Spacing();

            if (ImGui.Button(Localize("Support the Developer on Ko-fi")))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "https://ko-fi.com/sebastina",
                        UseShellExecute = true
                    });
                }
                catch { }
            }

            DrawDiagnosticReportSection();
        }

        private void DrawDiagnosticReportSection()
        {
            if ((DateTime.UtcNow - _lastDiagnosticEligibilityRefreshUtc).TotalSeconds >= 60)
            {
                _lastDiagnosticEligibilityRefreshUtc = DateTime.UtcNow;
                _plugin.RefreshDiagnosticReportEligibility();
            }

            ImGui.Spacing();
            ImGui.TextColored(new Vector4(0.7f, 0.9f, 1.0f, 1.0f), Localize("Error reports"));
            ImGui.Separator();
            ImGui.TextWrapped(
              Localize("If something isn't working, you can send recent plugin warnings and errors from your Dalamud log. Only XivMediaPlayer messages are included, not your whole log file."));

            if (!string.IsNullOrWhiteSpace(_plugin.DiagnosticReportBlockReason))
            {
                ImGui.TextColored(new Vector4(1f, 0.45f, 0.35f, 1f), _plugin.DiagnosticReportBlockReason);
            }

            if (_plugin.HasPendingDiagnosticReports)
            {
                ImGui.TextColored(new Vector4(1f, 0.7f, 0.3f, 1f),
                  string.Format(Localize("Detected {0} recent issue(s)."), _plugin.DiagnosticPendingCount));
            }
            else
            {
                ImGui.TextColored(new Vector4(0.5f, 0.8f, 0.5f, 1f), Localize("No recent plugin errors detected."));
            }

            bool autoSend = _plugin.Config.AutoSendDiagnosticLogs;
            if (!_plugin.CanSendDiagnosticReports)
            {
                ImGui.BeginDisabled();
            }
            if (ImGui.Checkbox(Localize("Automatically send error reports"), ref autoSend))
            {
                _plugin.Config.AutoSendDiagnosticLogs = autoSend;
                _plugin.Config.Save();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Localize("When enabled, recent plugin errors are uploaded automatically (at most once every 10 minutes)."));
            }
            if (!_plugin.CanSendDiagnosticReports)
            {
                ImGui.EndDisabled();
            }

            ImGui.InputText(Localize("What went wrong? (optional)"), ref _diagnosticUserNote, 256);

            bool canSend = _plugin.CanSendDiagnosticReports;
            if (_plugin.IsSendingDiagnosticLogs)
            {
                ImGui.BeginDisabled();
                ImGui.Button(Localize("Sending error report..."));
                ImGui.EndDisabled();
            }
            else
            {
                if (!canSend)
                {
                    ImGui.BeginDisabled();
                }
                if (ImGui.Button(Localize("Send error report")))
                {
                    string note = _diagnosticUserNote;
                    _plugin.SendDiagnosticReport(note);
                    _diagnosticUserNote = string.Empty;
                }
                if (!canSend)
                {
                    ImGui.EndDisabled();
                }
            }
        }

    }
}
