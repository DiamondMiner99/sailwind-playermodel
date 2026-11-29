using System;
using BepInEx.Bootstrap;
using UnityEngine;

namespace SailwindPlayerModel
{
    /// <summary>
    /// A message on the title screen when Sailwind Co-op was skipped because pander33's Sailwind LAN Co-op is installed
    /// beside it.
    ///
    /// Sailwind Co-op declares itself incompatible with that mod's GUID, so with both in the plugins folder BepInEx
    /// leaves ours out before any of its code runs, and the only trace is a line in the BepInEx log. This mod still
    /// loads then, so it is the one that can say so on screen.
    ///
    /// Decided once, on the first frame after every plugin has loaded. All three must hold:
    /// 1. Sailwind Co-op is not among the loaded plugins.
    /// 2. Sailwind LAN Co-op is.
    /// 3. Sailwind Co-op is installed: BepInEx's plugin cache lists its DLL in the plugins folder, or BepInEx's own
    ///    list of load errors has the line saying a plugin could not load because it is incompatible with the LAN
    ///    mod's GUID. Either is enough, since the cache can be switched off or stale.
    /// With Player Model installed on its own, or beside only the LAN mod, nothing is shown.
    ///
    /// Shown once per game launch: until it is dismissed, or until a game is started with it still up.
    /// </summary>
    internal static class CoopClashNotice
    {
        private const string LanCoopGuid = "com.sailwind.coop";
        private const string TitleText = "Sailwind Co-op did not load";
        private const string BodyText = "Sailwind LAN Co-op is also installed, and the two mods cannot run together.";
        private const string DismissText = "Dismiss";

        private static bool _decided, _show;
        private static GUIStyle _body;
        private static int _bodyBuild;

        /// <summary>Each frame, from MenuDriver.Update.</summary>
        public static void Tick()
        {
            if (!_decided)
            {
                _decided = true;
                try
                {
                    _show = Decide();
                    if (_show) Plugin.Log.LogWarning("Sailwind Co-op did not load because Sailwind LAN Co-op (" + LanCoopGuid +
                        ") is also installed and the two cannot run together. Showing a message on the title screen.");
                }
                catch (Exception e)
                {
                    _show = false;
                    Plugin.Log.LogWarning("Could not check whether Sailwind Co-op was skipped: " + e.Message);
                }
            }
            if (!_show) return;
            // Once a game is under way the cursor is locked and the button cannot be reached, so the message has had
            // its showing.
            if (GameState.playing) { _show = false; return; }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) _show = false;
        }

        private static bool Decide()
        {
            var loaded = Chainloader.PluginInfos;
            if (loaded == null || loaded.ContainsKey(Plugin.CoopGuid) || !loaded.ContainsKey(LanCoopGuid)) return false;

            bool installed = false;
            try { installed = Plugin.InstalledCoopVersion() != null; }
            catch (Exception e) { Plugin.Log.LogInfo("Could not read BepInEx's plugin cache for Sailwind Co-op: " + e.Message); }
            if (installed) return true;

            // BepInEx's line is "Could not load [name version] because it is incompatible with: guid, guid".
            var errors = Chainloader.DependencyErrors;
            if (errors == null) return false;
            foreach (var line in errors)
            {
                if (line == null) continue;
                int at = line.IndexOf("incompatible with", StringComparison.OrdinalIgnoreCase);
                if (at >= 0 && line.IndexOf(LanCoopGuid, at, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>From MenuDriver.OnGUI.</summary>
        public static void Draw()
        {
            if (!_show) return;
            SailwindUi.Ensure();
            if (_body == null || _bodyBuild != SailwindUi.Build)
            {
                _bodyBuild = SailwindUi.Build;
                _body = new GUIStyle(SailwindUi.Label) { wordWrap = true };
            }

            // Across the top of the screen, clear of the title menu in the middle: a click on a screen-space panel also
            // reaches whatever world-space menu button is behind it.
            float w = Mathf.Min(Screen.width - SailwindUi.Px(32f), SailwindUi.Px(560f));
            var panel = SailwindUi.Panel;
            float inner = w - panel.padding.horizontal;
            float gap = SailwindUi.Px(8f);
            float h = panel.padding.vertical
                + SailwindUi.Title.CalcHeight(new GUIContent(TitleText), inner) + SailwindUi.Title.margin.vertical
                + _body.CalcHeight(new GUIContent(BodyText), inner) + _body.margin.vertical
                + 2f * gap + SailwindUi.ButtonHeight + SailwindUi.Button.margin.vertical;
            var area = new Rect(Mathf.Round((Screen.width - w) * 0.5f), SailwindUi.Px(24f), w, Mathf.Ceil(h));

            bool dismiss = false;
            using (SailwindUi.UseSkin())
            {
                GUILayout.BeginArea(area, panel);
                try
                {
                    SailwindUi.TitleBand(TitleText);
                    GUILayout.Space(gap);
                    GUILayout.Label(BodyText, _body);
                    GUILayout.Space(gap);
                    GUILayout.BeginHorizontal();
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(DismissText, SailwindUi.Button, GUILayout.Width(SailwindUi.Px(140f)))) dismiss = true;
                    GUILayout.EndHorizontal();
                }
                finally { GUILayout.EndArea(); }
            }
            if (dismiss) _show = false;
        }
    }
}
