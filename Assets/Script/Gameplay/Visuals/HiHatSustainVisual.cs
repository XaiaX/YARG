// pattern: Imperative Shell
using System;
using System.Collections.Generic;
using UnityEngine;
using YARG.Core.Chart;
using YARG.Core.Engine.Drums;
using YARG.Core.Engine.Drums.Engines;
using YARG.Gameplay.Player;
using YARG.Settings;
using YARG.Themes;

namespace YARG.Gameplay.Visuals
{
    /// <summary>Player-owned ringing tails, independent of pooled cymbal gems and scoring.</summary>
    public sealed partial class HiHatSustainVisual : MonoBehaviour
    {
        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector2> _uv = new();
        private readonly List<Vector2> _fade = new();
        private readonly List<Vector2> _state = new();
        private readonly List<Vector4> _waves = new();
        private readonly List<Vector3> _envelopes = new();
        private readonly Dictionary<EliteHiHatSustain, int> _indices = new();
        private HiHatSustainExpansion[] _expansions = Array.Empty<HiHatSustainExpansion>();
        private HiHatSustainExpansion _carriedExpansion;
        private int[] _runEnds;
        private int[] _connectedStarts, _connectedEnds;
        private bool _roundedRings;
        private bool _connectSequential = true;
        private bool[] _pedalOrigins;
        private (Vector2 Head, Vector3 Tail)[] _rollOffsets;
        private float _headUV, _hatStrikeOffset;
        private readonly List<double> _rows = new();
        private readonly List<double> _rowBeats = new();
        private readonly List<Color> _colors = new();
        private readonly List<int> _triangles = new();
        private EliteDrumsEngine _engine;
        private Mesh _mesh;
        private Material _material;
        private float _width;
        private SyncTrack _sync;
        private Color _color;
        private Color _starPowerColor;
        private Color _splashColor;
        private Color _splashStarPowerColor;
        private bool[] _splash;

        private int _first;
        private double _lastTime = double.NegativeInfinity;
        private float _lastSpeed, _lastFarZ;
        private float _waitingOpacity = .28f, _heldOpacity = .33f;
        private float _waitingGlow = .35f, _heldGlow = .7f;
        private bool _appearanceApplied;

        public void Configure(EliteDrumsEngine engine, float center, float width, Color color)
        {
            _engine = engine ?? throw new ArgumentNullException(nameof(engine));
            _width = width;
            _sync = null;
            _hatStrikeOffset = 0f;
            _rollOffsets = null;
            ClearStompLeadIns();
            _indices.Clear();
            _carriedExpansion = default;
            var sustains = engine.HiHatSustains;
            _runEnds = HiHatSustainExpansion.FindRunEnds(sustains);
            _expansions = new HiHatSustainExpansion[sustains.Count];
            _pedalOrigins = new bool[sustains.Count];
            _splash = new bool[sustains.Count];
            for (int i = 0; i < sustains.Count; i++)
            {
                _indices.Add(sustains[i], i);
                foreach (var generator in sustains[i].Generators)
                    _splash[i] |= generator.IsSplash;
                _pedalOrigins[i] = HiHatSustainExpansion.HasVisiblePedal(sustains[i]);
            }
            _connectedStarts = new int[sustains.Count];
            _connectedEnds = new int[sustains.Count];
            for (int i = 0; i < sustains.Count; i++)
            {
                // A new pedal strike starts its own ringing footprint.
                bool joinsPrevious = i > 0 && _runEnds[i - 1] >= i && !_pedalOrigins[i];
                _connectedStarts[i] = joinsPrevious ? _connectedStarts[i - 1] : i;
            }
            for (int i = sustains.Count - 1; i >= 0; i--)
                _connectedEnds[i] = i + 1 < sustains.Count && _connectedStarts[i + 1] == _connectedStarts[i]
                    ? _connectedEnds[i + 1] : i;
            SetColors(color, color);
            SetSplashColors(color, color);
            _first = 0;
            _lastTime = double.NegativeInfinity;
            transform.localPosition = new Vector3(center, .012f, 0);
            if (_mesh != null)
            {
                _material.SetVector("_HeadRange", new Vector4(0, 1, 0, 0));
                _mesh.Clear();
                _appearanceApplied = false;
                RefreshAppearance();
                return;
            }
            InitializeMesh();
        }

        private void InitializeMesh()
        {
            var template = Resources.Load<Material>("HiHatSustain");
            if (template == null) throw new InvalidOperationException("Hi-hat sustain material is missing.");
            _material = new Material(template) { name = "Hi-hat sustain (player)" };
            _mesh = new Mesh { name = "Hi-hat ringing intervals" };
            _mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            gameObject.AddComponent<MeshRenderer>().sharedMaterial = _material;
            RefreshAppearance();
        }

        /// <summary>Head bounds are in the same player-local coordinates as the tail region.</summary>
        public void ConfigureEnvelopes(SyncTrack sync, float headCenter, float headWidth, float fretWidth)
        {
            if (sync == null || sync.Resolution == 0 || sync.Tempos.Count == 0)
                throw new ArgumentException("A timed sync track is required.", nameof(sync));
            if (!float.IsFinite(headCenter) || !float.IsFinite(headWidth) || headWidth <= 0)
                throw new ArgumentOutOfRangeException(nameof(headWidth));
            if (!float.IsFinite(fretWidth) || fretWidth <= 0)
                throw new ArgumentOutOfRangeException(nameof(fretWidth));
            _sync = sync;
            float relative = (headCenter - transform.localPosition.x) / _width + .5f;
            float half = headWidth / _width / 2;
            _material.SetVector("_HeadRange", new Vector4(Mathf.Clamp01(relative - half),
                Mathf.Clamp01(relative + half), _width, fretWidth));
        }

        internal void ConfigureRollHeads(EliteDrumsPlayer player)
        {
            _material.SetFloat("_StandingRings", player.Player.Profile.StandingHiHatRings ? 1f : 0f);
            _material.SetFloat("_WavesPerQuarter", player.Player.Profile.HiHatWaveSubdivision / 4f);
            _connectSequential = player.Player.Profile.ConnectSequentialOpenHats;
            _roundedRings = player.Player.ThemePreset?.ForceRoundedHiHatRings == true || player.Player.Profile.RoundedHiHatRings;
            _material.SetFloat("_RoundedRings", _roundedRings ? 1f : 0f);
            _rollOffsets = null;
            var range = _material.GetVector("_HeadRange");
            _headUV = (range.x + range.y) * .5f;
            _hatStrikeOffset = player.StaggeredRows?.StrikeOffsetFor((int)EliteDrumNote.EliteDrumPad.HiHat) ?? 0f;
            if (player.UsesStaggeredRows && !player.StaggeredRows.ThinBands) return;
            float localAxis = (_headUV - .5f) * _width;
            float baseCenter = transform.localPosition.x;
            int column = player.GetVisualPosition((int)EliteDrumNote.EliteDrumPad.HiHat);
            var sustains = _engine.HiHatSustains;
            for (int i = 0; i < sustains.Count; i++)
            {
                var generator = sustains[i].Generators[0];
                var edges = player.UsesStaggeredRows ? null : player.TryGetKickBoundaries(generator);
                bool slotted = player.TryGetRollSlot(generator, out float headCenter, out float headWidth);
                EliteStaggeredRows.Slot hatSlot = default;
                bool staggeredHat = player.StaggeredRows != null &&
                    player.StaggeredRows.TryGetHand((int)EliteDrumNote.EliteDrumPad.HiHat, generator.Time, out hatSlot);
                if (staggeredHat)
                {
                    headCenter = hatSlot.Center;
                    headWidth = hatSlot.Width;
                    slotted = true;
                }
                if (edges == null && !slotted) continue;
                if (!slotted)
                {
                    EliteDrumsRuntimeGeometry.GetRegion(player, generator, false, out headCenter, out headWidth);
                }
                // The shader's waiting head spans one fret. Store each mesh
                // edge's X offset at the waiting head and at full expansion.
                float scaleDelta = headWidth / range.w - 1f;
                float shift = headCenter - baseCenter - localAxis;
                var head = new Vector2(shift + (-_width / 2f - localAxis) * scaleDelta,
                    shift + (_width / 2f - localAxis) * scaleDelta);
                var tail = Vector3.zero;
                if (staggeredHat)
                {
                    var (center, width) = player.StaggeredRows.GetPedalFootprint(hatSlot);
                    if (player.Player.Profile.OneFretHiHatSustains)
                    {
                        center = headCenter;
                        width = headWidth;
                    }
                    tail = new Vector3(center - width / 2f - (baseCenter - _width / 2f), shift,
                        center + width / 2f - (baseCenter + _width / 2f));
                }
                else if (edges != null)
                {
                    int reach = player.Player.Profile.OneFretHiHatSustains ? 0 : 1;
                    float left = (edges[Mathf.Max(0, column - reach)] - .5f) * player.HighwayWidth;
                    float right = (edges[Mathf.Min(edges.Length - 1, column + reach + 1)] - .5f) * player.HighwayWidth;
                    float hat = ((edges[column] + edges[column + 1]) * .5f - .5f) * player.HighwayWidth;
                    tail = new Vector3(left - (baseCenter - _width / 2f), hat - (baseCenter + localAxis),
                        right - (baseCenter + _width / 2f));
                }
                _rollOffsets ??= new (Vector2, Vector3)[sustains.Count];
                _rollOffsets[i] = (head, tail);
            }
        }

        public void NotifyActivation(EliteHiHatSustain sustain, double time)
        {
            if (!double.IsFinite(time) || sustain == null || !_indices.TryGetValue(sustain, out int index)) return;
            _carriedExpansion = HiHatSustainExpansion.Activate(_carriedExpansion, index, _connectSequential ? _connectedEnds[index] : _runEnds[index], time, _pedalOrigins[index]);
            _expansions[index] = _carriedExpansion;
        }

        public void ResetInheritedWidth() => _carriedExpansion = default;

        private void Update() => RefreshAppearance();

        private void RefreshAppearance()
        {
            if (_material == null) return;
            var settings = SettingsManager.Settings;
            float waiting = Fraction(settings?.EliteHiHatWaitingOpacity.Value ?? 28, .28f, 1);
            float held = Fraction(settings?.EliteHiHatHeldOpacity.Value ?? 33, .33f, 1);
            float waitingGlow = Fraction(settings?.EliteHiHatWaitingGlow.Value ?? 35, .35f, 2);
            float heldGlow = Fraction(settings?.EliteHiHatHeldGlow.Value ?? 70, .7f, 2);
            bool opacityChanged = waiting != _waitingOpacity || held != _heldOpacity;
            if (_appearanceApplied && !opacityChanged && waitingGlow == _waitingGlow && heldGlow == _heldGlow) return;
            _waitingOpacity = waiting; _heldOpacity = held;
            _waitingGlow = waitingGlow; _heldGlow = heldGlow;
            _material.SetVector("_GlowLevels", new Vector4(waitingGlow, heldGlow, 0, 0));
            _appearanceApplied = true;
            // This component keeps updating while the gameplay loop is paused.
            if (opacityChanged && double.IsFinite(_lastTime) && _lastSpeed > 0) Render(_lastTime, _lastSpeed, _lastFarZ);
        }

        private static float Fraction(float percent, float fallback, float maximum)
        {
            return float.IsFinite(percent) ? Mathf.Clamp(percent * .01f, 0, maximum) : fallback;
        }

        public void SetSplashColors(Color normal, Color starPower)
        {
            _splashColor = SustainLine.GetBrighterColorIfTooDark(normal);
            _splashStarPowerColor = SustainLine.GetBrighterColorIfTooDark(starPower);
        }

        private Color RingColor(int index)
        {
            bool starPower = false;
            if (!((DrumsEngineParameters)_engine.BaseParameters).NoStarPowerOverlap || !_engine.EngineStats.IsStarPowerActive)
            {
                foreach (var generator in _engine.HiHatSustains[index].Generators)
                    starPower |= generator.IsStarPower;
            }
            if (_splash[index]) return starPower ? _splashStarPowerColor : _splashColor;
            return starPower ? _starPowerColor : _color;
        }

        public void SetColors(Color normal, Color starPower)
        {
            _color = SustainLine.GetBrighterColorIfTooDark(normal);
            _starPowerColor = SustainLine.GetBrighterColorIfTooDark(starPower);
        }

        public void SetBeatPhase(float phase)
        {
            if (_material != null && float.IsFinite(phase))
                _material.SetFloat("_BeatPhase", phase - Mathf.Floor(phase));
        }

        public void Render(double visualTime, float speed, float farZ)
        {
            if (_mesh == null || speed <= 0 || !double.IsFinite(visualTime)) return;
            _lastSpeed = speed; _lastFarZ = farZ;
            if (visualTime < _lastTime) _first = 0;
            _lastTime = visualTime;
            ClearGeometry();
            var sustains = _engine.HiHatSustains;
            while (_first < sustains.Count && sustains[_first].EndTime <= visualTime) _first++;
            double visibleEnd = visualTime + (farZ - TrackPlayer.STRIKE_LINE_POS) / speed;
            for (int i = _first; i < sustains.Count; i++)
            {
                var sustain = sustains[i];
                if (sustain.StartTime >= visibleEnd) break;
                // An early renewal already owns the ringing strip at the fret.
                // Do not draw the remaining front of the interval it replaced.
                if (_engine.ActiveHiHatSustain is { } active && !ReferenceEquals(active, sustain) &&
                    sustain.EndTick <= active.StartTick && active.StartTime > visualTime) continue;
                bool held = ReferenceEquals(sustain, _engine.ActiveHiHatSustain);
                bool missed = _engine.WasHiHatSustainBroken(sustain);
                bool carried = _connectSequential && _carriedExpansion.Contains(i) && !missed;
                if (!held && !carried && sustain.StartTime < _engine.CurrentTime)
                {
                    missed = true;
                    foreach (var generator in sustain.Generators)
                        if (generator.WasHit) { missed = _engine.WasHiHatSustainBroken(sustain); break; }
                }
                var color = missed ? Color.gray : RingColor(i);
                color.a = missed ? .12f : held || carried ? _heldOpacity : _waitingOpacity;
                AddInterval(sustain, i, held ? visualTime : Math.Max(visualTime, sustain.StartTime),
                    Math.Min(visibleEnd, sustain.EndTime), visualTime, speed, color, held || carried, missed);
            }
            AddStompLeadIns(visualTime, visibleEnd, speed);
            UploadGeometry(visualTime, farZ);
        }

        internal void PreviewSplash(float width, float length, Color color)
        {
            if (_mesh == null) InitializeMesh();
            RefreshAppearance();
            ClearGeometry();
            color.a = _waitingOpacity;
            _material.SetVector("_HeadRange", new Vector4(0f, 1f, width, width / 3f));
            const int SECTIONS = 12;
            for (int i = 0; i <= SECTIONS; i++)
            {
                float u = (float)i / SECTIONS;
                for (int end = 0; end <= 1; end++)
                {
                    _vertices.Add(new Vector3((u - .5f) * width, .012f, end * length));
                    _uv.Add(new Vector2(u, end));
                    _fade.Add(Vector2.right);
                    _state.Add(Vector2.up);
                    _waves.Add(new Vector4(0f, 0f, (1 - end) * length, end * length));
                    _envelopes.Add(new Vector3(1f, 2f, end));
                    _colors.Add(color);
                }
                if (i == 0) continue;
                int next = i * 2;
                _triangles.Add(next - 2); _triangles.Add(next - 1); _triangles.Add(next);
                _triangles.Add(next); _triangles.Add(next - 1); _triangles.Add(next + 1);
            }
            UploadGeometry(0, length + 1f);
        }

        private void ClearGeometry()
        {
            _vertices.Clear(); _uv.Clear(); _fade.Clear(); _state.Clear(); _waves.Clear(); _envelopes.Clear(); _colors.Clear(); _triangles.Clear();
        }

        private void UploadGeometry(double visualTime, float farZ)
        {
            _mesh.Clear();
            _mesh.SetVertices(_vertices); _mesh.SetUVs(0, _uv); _mesh.SetUVs(1, _fade); _mesh.SetUVs(2, _state);
            _mesh.SetUVs(3, _waves);
            _mesh.SetUVs(4, _envelopes);
            _mesh.SetColors(_colors); _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
            _material.SetFloat("_VisualTime", (float)visualTime);
            _material.SetFloat("_FarZ", farZ);
        }

        private void AddInterval(EliteHiHatSustain sustain, int index, double start, double end,
            double now, float speed, Color color, bool held, bool missed)
        {
            if (end <= start) return;
            var sustains = _engine.HiHatSustains;
            int firstIndex = _connectSequential ? _connectedStarts[index] : index;
            int lastIndex = _connectSequential ? _connectedEnds[index] : index;
            var firstSustain = sustains[firstIndex];
            var lastSustain = sustains[lastIndex];
            double duration = Math.Max(lastSustain.EndTime - firstSustain.StartTime, .000001);
            bool pedal = _pedalOrigins[index];
            double offset = _sync == null ? 0 : sustain.StartTime - _sync.TickToTime(sustain.StartTick);
            double front = held ? now : firstSustain.StartTime;
            double origin = QuarterNote(front);
            // A separate continuous clock avoids jumps when the fractional
            // quarter-note pulse wraps. One wave spacing takes one quarter.
            double slowPhase = QuarterNote(now);
            slowPhase -= Math.Floor(slowPhase);
            bool wideJoin = _wideOpenTails.Contains(index);
            float expansion = pedal || wideJoin || _roundedRings ? 1 : 0;
            if (!pedal && !wideJoin && !_roundedRings)
            {
                var source = _expansions[index];
                if (!source.IsValid && _carriedExpansion.Contains(index)) source = _carriedExpansion;
                if (source.IsValid)
                    expansion = source.Immediate ? 1 : Mathf.SmoothStep(0, 1,
                        (float)((QuarterNote(_engine.CurrentTime) - QuarterNote(source.OriginTime)) * 4));
                else if (held)
                    // A direct visual reconfiguration can retain the engine's active
                    // interval, but must never reconstruct cleared future inheritance.
                    expansion = Mathf.SmoothStep(0, 1,
                        (float)((QuarterNote(_engine.CurrentTime) - QuarterNote(sustain.StartTime)) * 4));
            }
            int ending = lastSustain.HasFade ? 0 : _pedalOrigins[lastIndex] ? 2 : 1;
            double fadeDuration = lastSustain.EndTime - lastSustain.FadeStartTime;
            double fadeQuarters = _sync == null ? 0 : Math.Min(.5,
                (lastSustain.EndTick - firstSustain.StartTick) / (double)_sync.Resolution);
            if (ending == 1)
            {
                // Isolated open hats get only a tiny soft edge at a clean cut.
                uint ticks = _sync == null ? 1 : Math.Max(1u, _sync.Resolution / 16);
                uint fadeTick = Math.Max(firstSustain.StartTick, lastSustain.EndTick - Math.Min(lastSustain.EndTick, ticks));
                fadeDuration = _sync == null ? Math.Min(.03, duration)
                    : _sync.TickToTime(lastSustain.EndTick) - _sync.TickToTime(fadeTick);
            }
            _rows.Clear(); _rows.Add(start);
            if (_sync != null)
            {
                foreach (var tempo in _sync.Tempos)
                {
                    double boundary = tempo.Time + offset;
                    if (boundary >= end) break;
                    if (boundary > start) _rows.Add(boundary);
                }
            }
            _rows.Add(end);
            var endColor = color;
            double blendStart = sustain.EndTime;
            if (_connectSequential && !missed && _runEnds[index] > index && _splash[index] != _splash[index + 1] &&
                !_engine.WasHiHatSustainBroken(sustains[index + 1]))
            {
                endColor = RingColor(index + 1);
                endColor.a = color.a;
                uint blendTicks = _sync == null ? 0 : Math.Min(_sync.Resolution / 4, (sustain.EndTick - sustain.StartTick) / 2);
                blendStart = _sync == null ? (sustain.StartTime + sustain.EndTime) * .5 :
                    _sync.TickToTime(sustain.EndTick - blendTicks) + offset;
                if (blendStart > start && blendStart < end)
                {
                    int position = _rows.BinarySearch(blendStart);
                    if (position < 0) _rows.Insert(~position, blendStart);
                }
            }
            _rowBeats.Clear();
            foreach (double time in _rows) _rowBeats.Add(QuarterNote(time));
            int first = _vertices.Count;
            // The highway bends vertices across X. Subdivide broad pedal tails so
            // their triangles follow that surface instead of cutting beneath it.
            int sections = Math.Max(1, Mathf.CeilToInt(_width / .06f));
            var (head, tail) = _rollOffsets?[index] ?? default;
            int nextIndex = Math.Min(index + 1, lastIndex);
            var (nextHead, nextTail) = _rollOffsets?[nextIndex] ?? default;
            // A renewal or pedal cut can be just as short, but only an authored end fades naturally.
            bool narrow = !pedal && !_splash[index] && sustain.HasFade && _sync != null &&
                sustain.EndTick - sustain.StartTick < _sync.Resolution / 2 &&
                ((DrumsEngineParameters)_engine.BaseParameters).EliteHiHatSustains == DrumsEngineParameters.SHORT_HI_HAT_RINGS;
            // Put a mesh column exactly on the bend between unequal neighbors.
            // Interpolating across that bend would move the wave axis off the fret.
            int axisSection = Mathf.RoundToInt(_headUV * sections);
            for (int i = 0; i <= sections; i++)
            {
                float u = (float)i / sections;
                if ((tail != Vector3.zero || nextTail != Vector3.zero) && axisSection > 0 && axisSection < sections)
                    u = i <= axisSection ? _headUV * i / axisSection :
                        Mathf.Lerp(_headUV, 1, (float)(i - axisSection) / (sections - axisSection));
                // Unequal neighboring fret widths put the hi-hat off-center
                // in its pedal footprint. Keep the wave axis on its receptor.
                float position = narrow ? Mathf.Lerp(_headUV, u, .75f) : u;
                float tailOffset = TailOffset(tail, position);
                float nextTailOffset = TailOffset(nextTail, position);
                float headOffset = Mathf.Lerp(head.x, head.y, position);
                float nextHeadOffset = Mathf.Lerp(nextHead.x, nextHead.y, position);
                for (int row = 0; row < _rows.Count; row++)
                    Add(position - .5f, u, headOffset, nextHeadOffset, tailOffset, nextTailOffset, _rows[row], _rowBeats[row]);
                if (i == 0) continue;
                for (int row = 0; row < _rows.Count - 1; row++)
                {
                    int previous = first + (i - 1) * _rows.Count + row;
                    int next = previous + _rows.Count;
                    _triangles.Add(previous); _triangles.Add(previous + 1); _triangles.Add(next);
                    _triangles.Add(next); _triangles.Add(previous + 1); _triangles.Add(next + 1);
                }
            }
            return;

            double QuarterNote(double time) => QuarterNoteAt(time, offset);

            void Add(float side, float u, float headOffset, float nextHeadOffset, float tailOffset, float nextTailOffset, double time, double beat)
            {
                float along = (float)((time - firstSustain.StartTime) / duration);
                float segment = (float)((time - sustain.StartTime) / (sustain.EndTime - sustain.StartTime));
                headOffset = Mathf.Lerp(headOffset, nextHeadOffset, segment);
                tailOffset = Mathf.Lerp(tailOffset, nextTailOffset, segment);
                float remainingOffset = (headOffset - tailOffset) * (1f - expansion);
                float strike = Mathf.Lerp(pedal ? 0f : _hatStrikeOffset, wideJoin || _pedalOrigins[nextIndex] ? 0f : _hatStrikeOffset, segment);
                float z = TrackPlayer.STRIKE_LINE_POS + strike + (float)(time - now) * speed;
                // The ringing tail opens from its own gem to the arrival-time
                // pedal footprint. A splash starts at the full footprint.
                _vertices.Add(new Vector3(side * _width + tailOffset + remainingOffset * (1f - along), 0, z));
                _uv.Add(new Vector2(u, (float)time));
                // Leave this unclamped: per-pixel clamping keeps the body opaque
                // until the actual fade boundary, even with only two mesh rows.
                float fade = ending == 2 || fadeDuration <= 0 ? 1 : (float)((lastSustain.EndTime - time) / fadeDuration);
                if (ending == 0 && fadeQuarters > 0)
                    fade = (float)((lastSustain.EndTick / (double)_sync.Resolution - beat) / fadeQuarters);
                _fade.Add(new Vector2(fade, held ? 1 : 0));
                _state.Add(new Vector2(missed ? 1 : 0, pedal ? 1 : 0));
                _waves.Add(new Vector4((float)(beat - origin), (float)slowPhase,
                    (float)(lastSustain.EndTime - time) * speed, wideJoin && !held ? 1 : (float)(time - front) * speed));
                // Full authored endpoints keep the waiting flare stable when the
                // visible geometry is clipped or its held front follows the fret.
                _envelopes.Add(new Vector3(expansion, ending, along));
                _colors.Add(time <= blendStart ? color :
                    Color.Lerp(color, endColor, (float)((time - blendStart) / (sustain.EndTime - blendStart))));
            }
        }

        private double QuarterNoteAt(double time, double offset)
        {
            if (_sync == null) return 0;
            // The public time-to-tick helpers round to integer MIDI ticks.
            // Interpolate within the tempo segment for smooth visual motion.
            double chartTime = time - offset;
            var tempo = _sync.Tempos.LowerBoundElement(chartTime) ?? _sync.Tempos[0];
            return tempo.Tick / (double)_sync.Resolution + (chartTime - tempo.Time) / tempo.SecondsPerBeat;
        }

        private float TailOffset(Vector3 edges, float u) => u < _headUV
            ? Mathf.Lerp(edges.x, edges.y, Mathf.InverseLerp(0, _headUV, u))
            : Mathf.Lerp(edges.y, edges.z, Mathf.InverseLerp(_headUV, 1, u));

        public void Clear(bool resetActivationTimes = true)
        {
            _mesh?.Clear();
            if (resetActivationTimes)
            {
                Array.Clear(_expansions, 0, _expansions.Length);
                _carriedExpansion = default;
            }
            _first = 0;
            _lastTime = double.NegativeInfinity;
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
