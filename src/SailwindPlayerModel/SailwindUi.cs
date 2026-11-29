using System;
using UnityEngine;

namespace SailwindPlayerModel
{
    /// <summary>
    /// The look of this mod's screen-space panels, for any mod to draw with: the parchment panel, the dark title
    /// band, flat outlined buttons, tabs, list rows, a text field and a framed scroll bar, all in Sailwind's own
    /// typeface and sized by <see cref="SailwindSkin.UiScale"/>.
    ///
    /// HOW TO USE IT. Call <see cref="Ensure()"/> at the top of OnGUI, then draw with the styles. For the scaled
    /// scroll bars, wrap the drawing in <c>using (SailwindUi.UseSkin()) { ... }</c>, and lay out in 1080p pixels
    /// through <see cref="Px"/>:
    /// <code>
    /// SailwindUi.Ensure();
    /// using (SailwindUi.UseSkin())
    /// {
    ///     GUILayout.BeginArea(new Rect(x, y, SailwindUi.Px(520f), SailwindUi.Px(400f)), SailwindUi.Panel);
    ///     SailwindUi.TitleBand("Friends");
    ///     _tab = SailwindUi.TabStrip(_tab, TabNames);
    ///     if (GUILayout.Button("Close", SailwindUi.Button)) Close();
    ///     GUILayout.EndArea();
    /// }
    /// </code>
    ///
    /// The styles are read fresh from here on every OnGUI call and never kept: they are rebuilt when the scale
    /// changes. A caller that builds styles of its own from these, or measures text with them, does that again
    /// whenever <see cref="Build"/> changes.
    ///
    /// SCALE. Everything is sized by multiplying 1080p numbers, never by GUI.matrix (see the note on
    /// <see cref="SailwindSkin.UiScale"/>). Two panels can ask for different scales in the same frame, one fitted to
    /// a small window and one not, so the styles for the last two scales asked for are both kept, and each caller's
    /// Ensure picks its own.
    ///
    /// FAILURE. If building the styles throws, this logs once and from then on gives every caller the fixed 1080p
    /// styles with the stock scroll bars (<see cref="Fallback"/>), so a panel still draws.
    /// </summary>
    public static class SailwindUi
    {
        /// <summary>One scale's styles, with the textures and skin made for it.</summary>
        private sealed class Set
        {
            public float S = 1f;
            public int Id;
            public int Edge = 1;
            public int Used;
            public bool Fixed;
            public float ButtonHeight = 34f;
            public GUIStyle Panel, Title, Label, Small, Section, Button, TabOn, TabOff, Row, RowOn, Field;
            public Texture2D FrameRest, FrameHover, FramePress, FrameOn, FrameField, ScrollThumb;
            public GUISkin Skin;

            public void Release()
            {
                foreach (var t in new[] { FrameRest, FrameHover, FramePress, FrameOn, FrameField, ScrollThumb })
                    if (t != null) UnityEngine.Object.Destroy(t);
                FrameRest = FrameHover = FramePress = FrameOn = FrameField = ScrollThumb = null;
                if (Skin != null) UnityEngine.Object.Destroy(Skin);
                Skin = null;
            }
        }

        // The last two scales asked for, and the fixed 1080p set used after a failure or on request.
        private static readonly Set[] _sets = new Set[2];
        private static Set _fixed;
        private static Set _current;
        private static int _nextId = 1, _clock;
        private static bool _failed, _skinFailed;
        // Solid fills do not depend on the scale, so they are made once and never freed.
        private static Texture2D _panelFill, _bandFill, _rowHoverFill, _scrollTrack;
        // The stock skin, kept from the first build so a caller who calls Ensure with a scaled skin already set
        // still gets styles made from the stock one.
        private static GUISkin _stock;
        // What the styles read as before the first Ensure: plain, so a caller that forgot it draws unstyled, not throws.
        private static readonly Set _empty = MakeEmpty();

        private static Set MakeEmpty()
        {
            var set = new Set();
            FillMissing(set);
            return set;
        }

        // ---- setup -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Call at the top of OnGUI, before reading any style. Makes sure the styles exist for the current
        /// <see cref="SailwindSkin.UiScale"/> and builds them again when it changes. Cheap when nothing changed.
        /// </summary>
        public static void Ensure()
        {
            Ensure(SailwindSkin.UiScale);
        }

        /// <summary>
        /// The same for a scale of the caller's own, for a panel that has to be held smaller than the setting to fit a
        /// small window. Every call in one OnGUI must pass the same scale.
        /// </summary>
        public static void Ensure(float scale)
        {
            if (_failed) { EnsureFixed(); return; }
            if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f) scale = 1f;
            try
            {
                Set free = null, oldest = null;
                for (int i = 0; i < _sets.Length; i++)
                {
                    var set = _sets[i];
                    if (set == null) { if (free == null) free = _sets[i] = new Set(); continue; }
                    if (set.Id != 0 && Mathf.Abs(set.S - scale) <= 0.0005f) { Use(set); return; }
                    if (oldest == null || set.Used < oldest.Used) oldest = set;
                }
                var into = free ?? oldest;
                // Whoever drew with the set being replaced reads the styles fresh on its next OnGUI and finds a new
                // Build, so nothing keeps a freed texture.
                into.Release();
                into.Id = 0;
                BuildSet(into, scale, true);
                Use(into);
            }
            catch (Exception e)
            {
                _failed = true;
                Plugin.Log.LogWarning("[UI] Could not build the panel styles for this scale, using the 1080p layout: " + e.Message);
                EnsureFixed();
            }
        }

        /// <summary>The fixed 1080p styles with the stock scroll bars, whatever the scale setting says.</summary>
        internal static void EnsureFixed()
        {
            if (_fixed == null || _fixed.Id == 0)
            {
                if (_fixed == null) _fixed = new Set { Fixed = true };
                try { BuildSet(_fixed, 1f, false); }
                catch (Exception e)
                {
                    // Nothing more to fall back to. Plain styles keep a caller's GUILayout calls from throwing.
                    if (!_fixedFailedLogged)
                    {
                        _fixedFailedLogged = true;
                        Plugin.Log.LogWarning("[UI] Could not build the 1080p panel styles either, panels are drawn unstyled: " + e.Message);
                    }
                    FillMissing(_fixed);
                    _fixed.Id = _nextId++;
                }
            }
            Use(_fixed);
        }

        private static bool _fixedFailedLogged;

        private static void Use(Set set)
        {
            set.Used = ++_clock;
            _current = set;
        }

        private static Set Current { get { return _current ?? _empty; } }

        private static void FillMissing(Set set)
        {
            if (set.Panel == null) set.Panel = new GUIStyle();
            if (set.Title == null) set.Title = new GUIStyle();
            if (set.Label == null) set.Label = new GUIStyle();
            if (set.Small == null) set.Small = new GUIStyle();
            if (set.Section == null) set.Section = new GUIStyle();
            if (set.Button == null) set.Button = new GUIStyle();
            if (set.TabOn == null) set.TabOn = new GUIStyle();
            if (set.TabOff == null) set.TabOff = new GUIStyle();
            if (set.Row == null) set.Row = new GUIStyle();
            if (set.RowOn == null) set.RowOn = new GUIStyle();
            if (set.Field == null) set.Field = new GUIStyle();
        }

        // ---- what a caller reads ------------------------------------------------------------------------------------

        /// <summary>The scale the current styles are built at: multiply 1080p layout numbers by this, or use <see cref="Px"/>.</summary>
        public static float Scale { get { return Current.S; } }

        /// <summary>
        /// Changes whenever the styles a caller is given were built again. A caller that copies these styles into its
        /// own, or measures text with them, compares this with the value it last saw and redoes that work on a change.
        /// </summary>
        public static int Build { get { return Current.Id; } }

        /// <summary>True once building the styles has failed and every caller is getting the fixed 1080p ones.</summary>
        public static bool Fallback { get { return _failed || Current.Fixed; } }

        /// <summary>A length given in 1080p pixels, at the current scale, in whole pixels.</summary>
        public static float Px(float referencePx)
        {
            return SailwindSkin.Px(referencePx, Current.S);
        }

        /// <summary>Padding or a margin given in 1080p pixels, at the current scale.</summary>
        public static RectOffset Offset(int left, int right, int top, int bottom)
        {
            return OffsetAt(Current.S, left, right, top, bottom);
        }

        /// <summary>The width in pixels of the ink edge round a button at the current scale (1 at 1080p).</summary>
        public static int Edge { get { return Current.Edge; } }

        /// <summary>The height of one line of button, for sizing rows and square icon buttons.</summary>
        public static float ButtonHeight { get { return Current.ButtonHeight; } }

        /// <summary>The parchment panel: pass to GUILayout.BeginArea or GUI.Box as the background of a whole panel.</summary>
        public static GUIStyle Panel { get { return Current.Panel; } }
        /// <summary>The dark band with light bold text across the top of a panel. See <see cref="TitleBand"/>.</summary>
        public static GUIStyle Title { get { return Current.Title; } }
        /// <summary>Ordinary ink text on the parchment, one line, not wrapped.</summary>
        public static GUIStyle Label { get { return Current.Label; } }
        /// <summary>Smaller faint italic text that wraps, for a status line or a note.</summary>
        public static GUIStyle Small { get { return Current.Small; } }
        /// <summary>A bold heading over a group of rows. See <see cref="SectionHeading"/>.</summary>
        public static GUIStyle Section { get { return Current.Section; } }
        /// <summary>The flat outlined button.</summary>
        public static GUIStyle Button { get { return Current.Button; } }
        /// <summary>The chosen tab: dark with light text. See <see cref="TabStrip"/>.</summary>
        public static GUIStyle TabOn { get { return Current.TabOn; } }
        /// <summary>A tab that is not chosen: the flat button with wider padding.</summary>
        public static GUIStyle TabOff { get { return Current.TabOff; } }
        /// <summary>A row of a list, drawn as a button: plain text, shaded under the mouse, clipped not wrapped.</summary>
        public static GUIStyle Row { get { return Current.Row; } }
        /// <summary>The picked row of a list: the title band's colors.</summary>
        public static GUIStyle RowOn { get { return Current.RowOn; } }
        /// <summary>A one line text field with a light fill and an ink edge.</summary>
        public static GUIStyle Field { get { return Current.Field; } }

        /// <summary>
        /// The stock skin with its scroll bars and sliders sized to the scale and the vertical scroll bar framed in
        /// the parchment palette, or null when the stock skin should be kept (after a failure). Set it with
        /// <see cref="UseSkin"/> rather than directly.
        /// </summary>
        public static GUISkin Skin { get { return Current.Skin; } }

        /// <summary>The panel's parchment fill, 1x1.</summary>
        public static Texture2D PanelFill { get { return _panelFill; } }
        /// <summary>The title band's dark fill, 1x1.</summary>
        public static Texture2D BandFill { get { return _bandFill; } }
        /// <summary>The faint shade under a hovered row, 1x1.</summary>
        public static Texture2D RowHoverFill { get { return _rowHoverFill; } }
        /// <summary>A button at rest: fill with an ink edge, to nine-slice with a border of <see cref="Edge"/>.</summary>
        public static Texture2D FrameRest { get { return Current.FrameRest; } }
        /// <summary>A button under the mouse.</summary>
        public static Texture2D FrameHover { get { return Current.FrameHover; } }
        /// <summary>A button held down, or the button of an open list.</summary>
        public static Texture2D FramePress { get { return Current.FramePress; } }
        /// <summary>A chosen button or tab: the dark fill.</summary>
        public static Texture2D FrameOn { get { return Current.FrameOn; } }

        // ---- the skin -----------------------------------------------------------------------------------------------

        /// <summary>
        /// Sets <see cref="Skin"/> as GUI.skin until the returned value is disposed, which puts back whatever skin was
        /// set before, even if the drawing in between throws. Use it in a using statement round a panel's drawing.
        /// Does nothing when there is no scaled skin.
        /// </summary>
        public static SkinScope UseSkin()
        {
            return new SkinScope(Current.Skin);
        }

        /// <summary>Returned by <see cref="UseSkin"/>. Dispose it to restore the previous GUI.skin.</summary>
        public struct SkinScope : IDisposable
        {
            private readonly GUISkin _previous;
            private readonly bool _set;

            internal SkinScope(GUISkin skin)
            {
                _previous = null;
                _set = false;
                if (skin == null) return;
                _previous = GUI.skin;
                GUI.skin = skin;
                _set = true;
            }

            /// <summary>Puts back the skin that was set before <see cref="UseSkin"/>.</summary>
            public void Dispose()
            {
                if (_set) GUI.skin = _previous;
            }
        }

        // ---- helpers that draw --------------------------------------------------------------------------------------

        /// <summary>The title band across the top of a panel, as one GUILayout row.</summary>
        public static void TitleBand(string text)
        {
            GUILayout.Label(text, Current.Title);
        }

        /// <summary>
        /// A row of tabs with a faint rule under it. Returns the tab to show: <paramref name="selected"/>, or the one
        /// just clicked. Each tab is <paramref name="tabWidth"/> pixels wide, or as wide as its text when that is 0.
        /// A caller whose rows change with the tab applies a change on the next Layout event, not at once.
        /// </summary>
        public static int TabStrip(int selected, string[] labels, float tabWidth = 0f)
        {
            int result = selected;
            GUILayout.BeginHorizontal();
            if (labels != null)
            {
                for (int i = 0; i < labels.Length; i++)
                {
                    var style = i == selected ? Current.TabOn : Current.TabOff;
                    bool hit = tabWidth > 0f
                        ? GUILayout.Button(labels[i], style, GUILayout.Width(tabWidth))
                        : GUILayout.Button(labels[i], style, GUILayout.ExpandWidth(false));
                    if (hit && i != selected) result = i;
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            Rule();
            return result;
        }

        /// <summary>A faint rule across the panel, then <paramref name="after"/> 1080p pixels of space.</summary>
        public static void Rule(float after = 6f)
        {
            var rule = GUILayoutUtility.GetRect(1f, Mathf.Max(1f, Px(1f)), GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                var old = GUI.color;
                GUI.color = SailwindSkin.InkFaint;
                GUI.DrawTexture(rule, Texture2D.whiteTexture);
                GUI.color = old;
            }
            GUILayout.Space(Px(after));
        }

        /// <summary>A section heading with a faint rule under it, <paramref name="above"/> 1080p pixels below what came before.</summary>
        public static void SectionHeading(string text, float above = 4f)
        {
            GUILayout.Space(Px(above));
            GUILayout.Label(text, Current.Section);
            Rule(4f);
        }

        /// <summary>
        /// Use in place of GUILayout.EndScrollView. IMGUI scrolls a wheel notch by a fixed 20 pixels per unit whatever
        /// the row size, so this hands the scroll view the wheel delta times the scale: a notch then moves the same
        /// number of rows at any scale. The raw delta goes back afterwards, used or not. At scale 1 the event is not
        /// touched.
        /// </summary>
        public static void EndScrollView()
        {
            var ev = Event.current;
            float s = Current.S;
            bool wheel = ev != null && ev.type == EventType.ScrollWheel && s != 1f;
            Vector2 rawDelta = wheel ? ev.delta : Vector2.zero;
            try
            {
                if (wheel) ev.delta = rawDelta * s;
                GUILayout.EndScrollView();
            }
            finally
            {
                if (wheel) ev.delta = rawDelta;
            }
        }

        // ---- helpers for a caller's own styles ---------------------------------------------------------------------

        /// <summary>
        /// Gives a style of the caller's the flat button look in every state: the framed fills, ink text, and light
        /// text on the dark fill when it is on.
        /// </summary>
        public static void Flat(GUIStyle style)
        {
            FlatWith(Current, style);
        }

        /// <summary>Sets every state of a style to one background and one text color.</summary>
        public static void SetAll(GUIStyle style, Texture2D background, Color text)
        {
            if (style == null) return;
            foreach (var state in new[] { style.normal, style.hover, style.active, style.focused, style.onNormal, style.onHover, style.onActive, style.onFocused })
            {
                state.background = background;
                state.textColor = text;
            }
        }

        /// <summary>
        /// A new square texture of <paramref name="fill"/> with an edge of <paramref name="edgeColor"/>,
        /// <paramref name="edge"/> pixels wide, to nine-slice with a border of that width. The caller owns it and
        /// destroys it when done.
        /// </summary>
        public static Texture2D FrameTexture(Color fill, Color edgeColor, int edge)
        {
            if (edge < 1) edge = 1;
            int size = edge * 2 + 2;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool rim = x < edge || y < edge || x >= size - edge || y >= size - edge;
                    px[y * size + x] = rim ? edgeColor : fill;
                }
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        // ---- building ---------------------------------------------------------------------------------------------

        private static void FlatWith(Set set, GUIStyle st)
        {
            if (st == null) return;
            st.border = new RectOffset(set.Edge, set.Edge, set.Edge, set.Edge);
            st.overflow = new RectOffset(0, 0, 0, 0);
            st.normal.background = set.FrameRest;
            st.hover.background = set.FrameHover;
            st.active.background = set.FramePress;
            st.focused.background = set.FrameRest;
            st.onNormal.background = set.FrameOn;
            st.onHover.background = set.FrameOn;
            st.onActive.background = set.FrameOn;
            st.onFocused.background = set.FrameOn;
            st.normal.textColor = st.hover.textColor = st.active.textColor = st.focused.textColor = SailwindSkin.InkColor;
            st.onNormal.textColor = st.onHover.textColor = st.onActive.textColor = st.onFocused.textColor = SailwindSkin.Parchment;
        }

        private static RectOffset OffsetAt(float s, int left, int right, int top, int bottom)
        {
            return new RectOffset(SailwindSkin.Px(left, s), SailwindSkin.Px(right, s), SailwindSkin.Px(top, s), SailwindSkin.Px(bottom, s));
        }

        private static GUIStyle Scaled(GUIStyle stock, float s)
        {
            return new GUIStyle(stock)
            {
                name = stock.name,   // thumbs and arrow buttons are looked up as this name plus a suffix
                fixedWidth = SailwindSkin.Px(stock.fixedWidth, s),
                fixedHeight = SailwindSkin.Px(stock.fixedHeight, s),
                margin = Scaled(stock.margin, s),
                padding = Scaled(stock.padding, s),
                overflow = Scaled(stock.overflow, s),
            };
        }

        private static RectOffset Scaled(RectOffset o, float s)
        {
            return new RectOffset(SailwindSkin.Px(o.left, s), SailwindSkin.Px(o.right, s),
                SailwindSkin.Px(o.top, s), SailwindSkin.Px(o.bottom, s));
        }

        /// <summary>The skin to build from: the stock one, even when a caller has one of ours set already.</summary>
        private static GUISkin StockSkin()
        {
            var now = GUI.skin;
            bool ours = false;
            foreach (var set in _sets) if (set != null && set.Skin != null && set.Skin == now) ours = true;
            if (!ours && now != null) _stock = now;
            return _stock != null ? _stock : now;
        }

        /// <summary>
        /// Build every style of a set at scale s. A full build also sizes the scroll bars; the fixed set after a
        /// failure keeps the stock ones.
        /// </summary>
        private static void BuildSet(Set set, float s, bool full)
        {
            set.S = s;
            // Sailwind's own parchment palette and typeface. See SailwindSkin for where the values come from and why
            // the font is usable at all.
            if (_panelFill == null) _panelFill = SailwindSkin.SolidTexture(SailwindSkin.Parchment);
            if (_bandFill == null) _bandFill = SailwindSkin.SolidTexture(SailwindSkin.ParchmentDark);
            if (_rowHoverFill == null)
            {
                Color shade = SailwindSkin.ParchmentDark;
                shade.a = 0.25f;
                _rowHoverFill = SailwindSkin.SolidTexture(shade);
            }
            if (_scrollTrack == null) _scrollTrack = SailwindSkin.SolidTexture(Color.Lerp(SailwindSkin.Parchment, SailwindSkin.ParchmentDark, 0.15f));

            // The stock skin's margins are scaled along with everything else rather than inherited as fixed pixels.
            var stock = StockSkin();

            set.Panel = new GUIStyle(stock.box) { padding = OffsetAt(s, 18, 18, 14, 14), margin = Scaled(stock.box.margin, s), alignment = TextAnchor.UpperLeft };
            set.Panel.normal.background = _panelFill;

            set.Title = new GUIStyle(stock.label)
            {
                fontSize = SailwindSkin.Px(24f, s), fontStyle = FontStyle.Bold, wordWrap = true,
                alignment = TextAnchor.MiddleLeft, padding = OffsetAt(s, 12, 12, 8, 8), margin = Scaled(stock.label.margin, s),
            }.WithFont();
            set.Title.normal.textColor = SailwindSkin.Parchment;   // light on the dark title band
            set.Title.normal.background = _bandFill;

            set.Label = new GUIStyle(stock.label)
            {
                fontSize = SailwindSkin.Px(19f, s), wordWrap = false, padding = OffsetAt(s, 4, 4, 6, 6), margin = Scaled(stock.label.margin, s),
            }.WithFont();
            set.Label.normal.textColor = SailwindSkin.InkColor;

            set.Small = new GUIStyle(set.Label) { fontSize = SailwindSkin.Px(16f, s), fontStyle = FontStyle.Italic, wordWrap = true };
            set.Small.normal.textColor = SailwindSkin.InkFaint;

            set.Section = new GUIStyle(set.Label) { fontSize = SailwindSkin.Px(17f, s), fontStyle = FontStyle.Bold, padding = OffsetAt(s, 4, 4, 8, 2) };
            // Darker than the faint ink, which was too light to read on the parchment: between the title band and the ink.
            set.Section.normal.textColor = Color.Lerp(SailwindSkin.ParchmentDark, SailwindSkin.InkColor, 0.4f);

            // FLAT CONTROLS in the parchment palette, in place of Unity's gray beveled ones: a fill with an ink edge as
            // wide as the scale (1 px at 1080p), lighter at rest, warmer under the mouse, darker pressed, and dark with
            // light text when chosen. Each is a small square nine-sliced by the styles, so any size of button keeps a
            // thin edge.
            set.Edge = Mathf.Max(1, Mathf.RoundToInt(s));
            Color ink = SailwindSkin.ParchmentDark;
            set.FrameRest = FrameTexture(Color.Lerp(SailwindSkin.Parchment, SailwindSkin.ButtonPlate, 0.45f), ink, set.Edge);
            set.FrameHover = FrameTexture(SailwindSkin.ButtonPlate, ink, set.Edge);
            set.FramePress = FrameTexture(Color.Lerp(SailwindSkin.Parchment, SailwindSkin.ParchmentDark, 0.28f), ink, set.Edge);
            set.FrameOn = FrameTexture(SailwindSkin.ParchmentDark, ink, set.Edge);
            set.FrameField = FrameTexture(Color.Lerp(SailwindSkin.Parchment, Color.white, 0.3f), ink, set.Edge);
            set.ScrollThumb = FrameTexture(Color.Lerp(SailwindSkin.Parchment, SailwindSkin.ParchmentDark, 0.45f), ink, set.Edge);

            set.Button = new GUIStyle(stock.button)
            {
                fontSize = SailwindSkin.Px(19f, s), padding = OffsetAt(s, 10, 10, 5, 5), margin = Scaled(stock.button.margin, s),
            }.WithFont();
            FlatWith(set, set.Button);
            set.ButtonHeight = Mathf.Ceil(set.Button.CalcSize(new GUIContent("Ag")).y);

            set.TabOff = new GUIStyle(set.Button) { padding = OffsetAt(s, 16, 16, 6, 6) };
            set.TabOn = new GUIStyle(set.TabOff);
            SetAll(set.TabOn, set.FrameOn, SailwindSkin.Parchment);

            // List rows: plain ink on the parchment, shaded under the mouse, and the picked one in the title band's
            // colors. Clipped rather than wrapped, so a long name cannot push a column sideways.
            set.Row = new GUIStyle(set.Label)
            {
                alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, padding = OffsetAt(s, 8, 8, 5, 5), margin = OffsetAt(s, 0, 0, 1, 1),
            };
            set.Row.normal.background = null;
            set.Row.hover.background = _rowHoverFill;
            set.Row.hover.textColor = SailwindSkin.InkColor;
            set.Row.active.background = _rowHoverFill;
            set.Row.active.textColor = SailwindSkin.InkColor;
            set.RowOn = new GUIStyle(set.Row);
            set.RowOn.normal.background = _bandFill;
            set.RowOn.normal.textColor = SailwindSkin.Parchment;
            set.RowOn.hover.background = _bandFill;
            set.RowOn.hover.textColor = SailwindSkin.Parchment;
            set.RowOn.active.background = _bandFill;
            set.RowOn.active.textColor = SailwindSkin.Parchment;

            set.Field = new GUIStyle(stock.textField)
            {
                fontSize = SailwindSkin.Px(19f, s), padding = OffsetAt(s, 6, 6, 5, 5), margin = Scaled(stock.textField.margin, s), clipping = TextClipping.Clip,
            }.WithFont();
            SetAll(set.Field, set.FrameField, SailwindSkin.InkColor);
            set.Field.border = new RectOffset(set.Edge, set.Edge, set.Edge, set.Edge);

            if (full) BuildSkin(set, stock, s);
            set.Id = _nextId++;
        }

        /// <summary>
        /// Size the scroll bars to the scale. IMGUI finds a scroll bar's thumb and arrow buttons by name in GUI.skin,
        /// so passing a bigger scroll bar style to BeginScrollView alone would leave a 15 px thumb in a wide track; the
        /// skin has to carry them. A copy of the stock skin with scaled copies of the stock scroll bar styles. A
        /// failure keeps the stock scroll bars for the session; the mouse wheel scrolls either way.
        /// </summary>
        private static void BuildSkin(Set set, GUISkin stock, float s)
        {
            if (_skinFailed || stock == null) return;
            try
            {
                set.Skin = UnityEngine.Object.Instantiate(stock);
                set.Skin.hideFlags = HideFlags.HideAndDontSave;
                set.Skin.verticalScrollbar = Scaled(stock.verticalScrollbar, s);
                set.Skin.verticalScrollbarThumb = Scaled(stock.verticalScrollbarThumb, s);
                // A plain track and a framed thumb, not Unity's gray ones.
                SetAll(set.Skin.verticalScrollbar, _scrollTrack, SailwindSkin.InkColor);
                set.Skin.verticalScrollbar.border = new RectOffset(0, 0, 0, 0);
                SetAll(set.Skin.verticalScrollbarThumb, set.ScrollThumb, SailwindSkin.InkColor);
                set.Skin.verticalScrollbarThumb.border = new RectOffset(set.Edge, set.Edge, set.Edge, set.Edge);
                set.Skin.verticalScrollbarUpButton = Scaled(stock.verticalScrollbarUpButton, s);
                set.Skin.verticalScrollbarDownButton = Scaled(stock.verticalScrollbarDownButton, s);
                set.Skin.horizontalScrollbar = Scaled(stock.horizontalScrollbar, s);
                set.Skin.horizontalScrollbarThumb = Scaled(stock.horizontalScrollbarThumb, s);
                set.Skin.horizontalScrollbarLeftButton = Scaled(stock.horizontalScrollbarLeftButton, s);
                set.Skin.horizontalScrollbarRightButton = Scaled(stock.horizontalScrollbarRightButton, s);
                set.Skin.horizontalSlider = Scaled(stock.horizontalSlider, s);
                set.Skin.horizontalSliderThumb = Scaled(stock.horizontalSliderThumb, s);
            }
            catch (Exception e)
            {
                _skinFailed = true;
                try { if (set.Skin != null) UnityEngine.Object.Destroy(set.Skin); }
                catch { }
                set.Skin = null;
                Plugin.Log.LogWarning("[UI] Could not size the scroll bars, keeping the stock ones: " + e.Message);
            }
        }
    }
}
