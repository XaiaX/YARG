using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YARG.Core.Chart;
using YARG.Core.Game;
using YARG.Helpers.Extensions;
using YARG.Helpers.Authoring;
using YARG.Themes;
using static YARG.Core.Game.ColorProfile;

namespace YARG.Gameplay.Visuals
{
    public readonly struct HighwayOrderingInfo
    {
        public HighwayOrderingInfo(int position, int colorIndex)
        {
            Position = position;
            ColorIndex = colorIndex;
        }

        public int Position { get; }
        public int ColorIndex { get; }
    }

    public class FretArray : MonoBehaviour
    {
        private const float WIDTH_NUMERATOR   = 2f;
        private const float WIDTH_DENOMINATOR = 5f;

        public bool DontFlipColorsLeftyFlip;
        public bool UseKickFrets;

        [SerializeField]
        private float _trackWidth = 2f;
        internal float TrackWidth { set => _trackWidth = value; }

        [Space]
        [SerializeField]
        private Transform _leftKickFretPosition;
        [SerializeField]
        private Transform _rightKickFretPosition;

        private readonly Dictionary<int, Fret> _frets = new();
        private readonly List<(Fret Fret, int PrimaryColorIndex, int SecondaryColorIndex)> _fretColorBindings = new();
        private readonly List<KickFret> _kickFrets = new();
        private Transform[] _columnFrets;
        internal IReadOnlyList<Transform> PreviewColumns => _columnFrets;
        internal IReadOnlyList<KickFret> PreviewKickFrets => _kickFrets;
        private float[] _columnEdges;
        private bool _resized;
        private Fret[] _automaticFrets;
        private readonly List<(int Pad, Transform Target)> _thinBands = new();

        private Transform _thinBandSupport;
        private Transform _singleRowBacking;
        private bool _usesSingleRowBacking;
        private MeshRenderer _centerStrip;
        private bool _candyFinish;
        internal MeshRenderer ThinBandDivider { get; private set; }

        internal static (Color Drum, Color Cymbal, bool Paired) GetLaneTints(
            EliteDrumsResolvedLane lane, EliteDrumsColors colors, EliteDrumsLayoutPreset preset)
        {
            Color? drum = null, cymbal = null;
            string primary = null;
            foreach (var merge in preset?.Merges ?? Array.Empty<EliteDrumsLayoutMerge>())
                if (EliteDrumsCymbalPairs.TryGetMerge(merge, out var pair) && lane.EffectiveIds.Contains(pair.EffectiveId))
                    primary = pair.PrimarySource;
            foreach (var source in lane.Sources)
            {
                var role = source switch
                {
                    "snare" => EliteDrumsColorRole.Snare,
                    "tom1" => EliteDrumsColorRole.Tom1,
                    "tom2" => EliteDrumsColorRole.Tom2,
                    "tom3" => EliteDrumsColorRole.Tom3,
                    "hi-hat" => EliteDrumsColorRole.HatIndifferent,
                    "left-crash" => EliteDrumsColorRole.LeftCrash,
                    "ride" => EliteDrumsColorRole.Ride,
                    "right-crash" => EliteDrumsColorRole.RightCrash,
                    "kick2" => EliteDrumsColorRole.DoubleKick,
                    _ => EliteDrumsColorRole.Kick
                };
                var color = colors.GetNoteColor(role).ToUnityColor();
                if (source is "hi-hat" or "left-crash" or "ride" or "right-crash")
                {
                    if (primary == null || primary == source) cymbal ??= color;
                }
                else drum ??= color;
            }
            return (drum ?? cymbal.Value, cymbal ?? drum.Value, drum.HasValue && cymbal.HasValue);
        }

        internal void ApplyAutomaticColors(EliteDrumsResolvedLayout layout, EliteDrumsColors colors, bool lefty, EliteDrumsLayoutPreset preset, EliteFretGradient gradient)
        {
            _automaticFrets = new Fret[layout.Lanes.Count];
            foreach (var lane in layout.Lanes)
            {
                int column = lefty ? layout.Lanes.Count - 1 - lane.Index : lane.Index;
                var fret = _columnFrets[column]?.GetComponent<Fret>();
                if (fret == null) continue;
                var tints = GetLaneTints(lane, colors, preset);
                fret.SetKitColors(tints.Drum, tints.Cymbal, lefty, tints.Paired, gradient);
                if (tints.Paired) _automaticFrets[column] = fret;
            }
        }

        internal void SetColumnVisibility(bool visible)
        {
            if (_usesSingleRowBacking) _singleRowBacking.gameObject.SetActive(visible);
            foreach (var fret in _columnFrets)
                if (fret != null) fret.gameObject.SetActive(visible);
        }

        internal void PlaceStaggeredRows(EliteStaggeredRows rows, EliteDrumsResolvedLayout layout,
            EliteDrumsColors colors, EliteDrumsLayoutPreset preset, bool automaticColors)
        {
            _thinBands.Clear();
            if (rows.ThinBands)
            {
                if (_thinBandSupport == null)
                {
                    var support = Resources.Load<GameObject>("EliteStrikeSupport");
                    _thinBandSupport = Instantiate(support, transform, false).transform;
                    _centerStrip = _thinBandSupport.Find("Center metal strip").GetComponent<MeshRenderer>();
                    foreach (var child in _thinBandSupport.GetComponentsInChildren<Renderer>())
                        child.gameObject.layer = gameObject.layer;
                }
                _centerStrip.gameObject.SetActive(!rows.Triangles);
                ThinBandDivider = rows.Triangles ? null : _centerStrip;
                _thinBandSupport.localScale = new Vector3(_trackWidth, 1f, 1f);
            }
            if (_thinBandSupport != null) _thinBandSupport.gameObject.SetActive(rows.ThinBands);
            var placed = new HashSet<int>();
            foreach (var (pad, _) in rows.Ordering)
            {
                if (!rows.TryGetHand(pad, out var slot) || !placed.Add(slot.Index)) continue;
                var fret = _frets[pad];
                fret.transform.localPosition = new Vector3(slot.Center, 0f, slot.ReceptorOffset);
                fret.transform.localScale = new Vector3(slot.Width / EliteDrumsRuntimeGeometry.AUTHORED_FRET_WIDTH, 1f, rows.SpansBothRows(pad) ? 1.7f : .85f);
                if (rows.ThinBands)
                {
                    bool kick = pad == (int) EliteDrumNote.EliteDrumPad.Kick || pad == Player.EliteDrumsPlayer.SECOND_KICK_RECEPTOR;
                    var shape = rows.SpansBothRows(pad) ? ThinBandShape.SingleRow : kick ? ThinBandShape.Kick : Player.EliteDrumsPlayer.IsCymbal(pad) ? ThinBandShape.Cymbal : ThinBandShape.Drum;
                    if (rows.Triangles && !rows.IsTriangle(slot.Index)) shape = ThinBandShape.SingleRow;
                    fret.ShowThinBand(shape, rows.Triangles, _candyFinish);
                    _thinBands.Add((pad, fret.transform));
                    PlaceBand(fret.transform, rows, slot, double.NegativeInfinity);
                }
                if (!automaticColors) continue;
                string source = pad == Player.EliteDrumsPlayer.SECOND_KICK_RECEPTOR ? "kick2" :
                    pad == (int) EliteDrumNote.EliteDrumPad.Kick && layout.KickMode == EliteDrumsLayoutKickMode.Split
                        ? "kick1" : Player.EliteDrumsPlayer.GetLayoutSource(pad);
                var lane = layout.Lanes[layout.SourceToLane[source]];
                var tints = GetLaneTints(lane, colors, preset);
                var tint = Player.EliteDrumsPlayer.IsCymbal(pad) ? tints.Cymbal : tints.Drum;
                fret.SetKitColors(tint, tint, false, false, default);
            }
        }

        internal void UpdateThinBands(EliteStaggeredRows rows, double time)
        {
            if (!rows.MoveFrets) return;
            foreach (var (pad, target) in _thinBands)
            {
                if (!rows.TryGetHand(pad, time, out var slot)) continue;
                PlaceBand(target, rows, slot, time);
            }
        }

        private static void PlaceBand(Transform target, EliteStaggeredRows rows, EliteStaggeredRows.Slot slot, double time)
        {
            target.localPosition = new Vector3(slot.Center, 0f, rows.Triangles ? 0f : slot.ReceptorOffset);
            target.localScale = new Vector3(rows.FaceWidth(slot, time) / EliteDrumsRuntimeGeometry.AUTHORED_FRET_WIDTH, 1f, 1f);
        }

        internal void UpdateColorSplit(EliteDrumsRollLayout layout, double time)
        {
            if (_automaticFrets == null || layout == null || !layout.HasExpansion) return;
            double quarter = layout.QuarterAt(time);
            for (int i = 0; i < _automaticFrets.Length; i++)
                _automaticFrets[i]?.SetColorSplit(layout.ExpansionAtQuarter(i, quarter));
        }

        private readonly List<int> _activeFrets  = new();
        private readonly List<int> _pulsingFrets = new();
        private          float     _pulseDuration;

        private readonly HashSet<int> _usedFretIndexes = new();

        /*
         * Overload for instruments where lefty flip does not affect color (e.g. a lefty-flipped Green Fret on 5F Guitar is still green, just laterally shifted).
         * Acts as a convenience so that you can just pass in a mapping of note type to lateral position, and it will create HighwayOrderingInfos that use the note
         * type as the color index.
         *
         * On Drums, lefty flip affects position and color separately (e.g. a lefty flipped Red Drum becomes green in addition to being shifted), so you need to
         * provide HighwayOrderingInfos directly.
         */
        #nullable enable
        public void Initialize(Dictionary<int, int> highwayOrdering, int laneCount, GameObject? kickFretPrefab,
            IFretColorProvider fretColorProvider, ThemePreset themePreset, VisualStyle style, bool dualHalfFrets = false)
        {
            var derivedDictionary = new Dictionary<int, HighwayOrderingInfo>();

            foreach (var (noteType, position) in highwayOrdering)
            {
                derivedDictionary.Add(noteType, new(position, noteType));
            }

            Initialize(derivedDictionary, laneCount, kickFretPrefab, fretColorProvider, themePreset, style, dualHalfFrets);
        }

        public void Initialize(Dictionary<int, HighwayOrderingInfo> highwayOrdering, int laneCount,
            GameObject? kickFretPrefab, IFretColorProvider fretColorProvider, ThemePreset themePreset, VisualStyle style)
        {
            Initialize(highwayOrdering, laneCount, kickFretPrefab, fretColorProvider, themePreset, style, false);
        }

        // Overload with dual-half fret support (for 6-fret guitar)
        public void Initialize(Dictionary<int, HighwayOrderingInfo> highwayOrdering, int laneCount,
            GameObject? kickFretPrefab, IFretColorProvider fretColorProvider, ThemePreset themePreset, VisualStyle style,
            bool dualHalfFrets)
        {
            // Elite borrows the five-lane fret effects; its layout places its own receptors.
            var fretStyle = style == VisualStyle.EliteDrums ? VisualStyle.FiveLaneDrums : style;
            Initialize(highwayOrdering, laneCount, kickFretPrefab, fretColorProvider,
                ThemeManager.Instance.CreateFretPrefabFromTheme(themePreset, fretStyle), dualHalfFrets);
            if ((themePreset == ThemePreset.FourteenNightFiesta || themePreset == ThemePreset.Elite) &&
                style is VisualStyle.FiveFretGuitar or VisualStyle.FiveLaneKeys or
                    VisualStyle.FourLaneDrums or VisualStyle.FiveLaneDrums or VisualStyle.EliteDrums)
            {
                foreach (var binding in _fretColorBindings)
                    binding.Fret.ShowThinBand(ThinBandShape.SingleRow);

                // Reuse the dark split-row base beneath the gutters and round corners.
                if (_singleRowBacking == null)
                {
                    var support = Resources.Load<GameObject>("EliteStrikeSupport");
                    _singleRowBacking = Instantiate(support.transform.Find("Drum gem base"), transform, false);
                    _singleRowBacking.gameObject.layer = gameObject.layer;
                }
                _singleRowBacking.localScale = new Vector3(_trackWidth, .045f, .20f);
                _singleRowBacking.gameObject.SetActive(true);
                _usesSingleRowBacking = true;
            }
        }

        internal void InitializeEliteRowEffects(Dictionary<int, HighwayOrderingInfo> ordering, int laneCount,
            IFretColorProvider colors, ThemePreset theme)
        {
            // PlaceStaggeredRows supplies the receptor shape for each hand and foot.
            _candyFinish = theme == ThemePreset.FourteenNightFiesta || theme == ThemePreset.Elite;
            var prefab = ThemeManager.Instance.CreateFretPrefabFromTheme(theme, VisualStyle.FiveLaneDrums);
            Initialize(ordering, laneCount, null, colors, prefab);
        }

        /// <summary>Initializes frets from an explicitly loaded model prefab.</summary>
        public void Initialize(Dictionary<int, HighwayOrderingInfo> highwayOrdering, int laneCount,
            GameObject? kickFretPrefab, IFretColorProvider fretColorProvider, GameObject fretPrefab,
            bool dualHalfFrets = false)
        {
            // A player may be initialized again after a practice/session reset.
            // Shared pad identities reference the same receptor; destroy it only once.
            foreach (var binding in _fretColorBindings)
            {
                if (binding.Fret != null)
                {
                    binding.Fret.gameObject.SetActive(false);
                    Destroy(binding.Fret.gameObject);
                }
            }
            foreach (var kick in _kickFrets)
            {
                if (kick != null)
                {
                    kick.gameObject.SetActive(false);
                    Destroy(kick.gameObject);
                }
            }
            _frets.Clear();
            _thinBands.Clear();
            if (_thinBandSupport != null) _thinBandSupport.gameObject.SetActive(false);
            if (_singleRowBacking != null) _singleRowBacking.gameObject.SetActive(false);
            _usesSingleRowBacking = false;
            _fretColorBindings.Clear();
            _usedFretIndexes.Clear();
            _activeFrets.Clear();
            _pulsingFrets.Clear();
            var fretsByPosition = new Dictionary<int, Fret>();
            _automaticFrets = null;
            _columnFrets = new Transform[laneCount];
            _columnEdges = new float[laneCount + 1];
            _resized = false;
            foreach (var (noteType, highwayOrderingInfo) in highwayOrdering)
            {
                // Several authored kit pieces can share one physical highway fret.
                if (fretsByPosition.TryGetValue(highwayOrderingInfo.Position, out var existingFret))
                {
                    _frets[noteType] = existingFret;
                    continue;
                }
                _usedFretIndexes.Add(highwayOrderingInfo.Position);
                var fret = Instantiate(fretPrefab, transform);
                fret.SetActive(true);

                // Position
                float x = _trackWidth / laneCount * (highwayOrderingInfo.Position + 0.5f) - _trackWidth / 2f;
                fret.transform.localPosition = new Vector3(x, 0f, 0f);

                // Scale
                float scale = (_trackWidth / WIDTH_NUMERATOR) / (laneCount / WIDTH_DENOMINATOR);
                fret.transform.localScale = new Vector3(scale, 1f, 1f);

                var fretComp = fret.GetComponent<Fret>();
                _columnFrets[highwayOrderingInfo.Position] = fret.transform;

                if (dualHalfFrets)
                {
                    // Primary = first fret (Black), Secondary = second fret (White)
                    // Since enum order is Black1, White1, Black2, etc., first occurrence is Black
                    var primaryColor = fretColorProvider.GetFretColor(highwayOrderingInfo.ColorIndex);
                    var primaryInner = fretColorProvider.GetFretInnerColor(highwayOrderingInfo.ColorIndex);
                    var primaryParticles = fretColorProvider.GetParticleColor(highwayOrderingInfo.ColorIndex);

                    // Find secondary color (next fret in same position)
                    int secondaryColorIndex = -1;
                    foreach (var (otherNoteType, otherInfo) in highwayOrdering)
                    {
                        if (otherInfo.Position == highwayOrderingInfo.Position && otherNoteType != noteType)
                        {
                            secondaryColorIndex = otherInfo.ColorIndex;
                            break;
                        }
                    }

                    var secondaryColor = secondaryColorIndex != -1
                        ? fretColorProvider.GetFretColor(secondaryColorIndex)
                        : primaryColor;
                    var secondaryInner = secondaryColorIndex != -1
                        ? fretColorProvider.GetFretInnerColor(secondaryColorIndex)
                        : primaryInner;
                    var secondaryParticles = secondaryColorIndex != -1
                        ? fretColorProvider.GetParticleColor(secondaryColorIndex)
                        : primaryParticles;

                    fretComp.Initialize(
                        primaryColor, primaryInner, primaryParticles,
                        fretColorProvider.GetParticleColor((int)FiveFretGuitarFret.Open),
                        secondaryColor, secondaryInner, secondaryParticles
                    );
                }
                else
                {
                    fretComp.Initialize(
                        fretColorProvider.GetFretColor(highwayOrderingInfo.ColorIndex),
                        fretColorProvider.GetFretInnerColor(highwayOrderingInfo.ColorIndex),
                        fretColorProvider.GetParticleColor(highwayOrderingInfo.ColorIndex),
                        fretColorProvider.GetParticleColor((int)FiveFretGuitarFret.Open)
                    );
                }

                _frets[noteType] = fretComp;
                fretsByPosition[highwayOrderingInfo.Position] = fretComp;
                int secondaryBindingIndex = -1;
                if (dualHalfFrets)
                {
                    foreach (var (otherNoteType, otherInfo) in highwayOrdering)
                    {
                        if (otherInfo.Position == highwayOrderingInfo.Position && otherNoteType != noteType)
                        {
                            secondaryBindingIndex = otherInfo.ColorIndex;
                            break;
                        }
                    }
                }
                _fretColorBindings.Add((fretComp, highwayOrderingInfo.ColorIndex, secondaryBindingIndex));
            }

            _kickFrets.Clear();
            if (kickFretPrefab is not null && UseKickFrets)
            {
                // Spawn in kick frets
                var leftKick = Instantiate(kickFretPrefab, transform);
                leftKick.SetActive(true);
                var rightKick = Instantiate(kickFretPrefab, transform);
                rightKick.SetActive(true);

                // Position kick frets
                leftKick.transform.localPosition = _leftKickFretPosition.localPosition + Vector3.left * ((_trackWidth - 2f) * .5f);
                rightKick.transform.localPosition = _rightKickFretPosition.localPosition + Vector3.right * ((_trackWidth - 2f) * .5f);
                rightKick.transform.localScale = rightKick.transform.localScale.InvertX();

                // Add kick frets
                _kickFrets.Add(leftKick.GetComponent<KickFret>());
                _kickFrets.Add(rightKick.GetComponent<KickFret>());
            }

            // Start with all frets active, they will be set inactive once TrackPlayer figures itself out
            foreach (var fretIdx in _frets.Keys)
            {
                _activeFrets.Add(fretIdx);
            }

            foreach (var kickFret in _kickFrets)
            {
                // 0 resolves to kick in both FourLaneDrumsFret and FiveFretDrumsFret, so it isn't worth doing this the "right"
                // way via an extra argument. If another format comes along that wants something other than 0 for the kick fret
                // color profile index, this should be updated to remove the magic number
                kickFret.Initialize(fretColorProvider.GetFretColor(0));
            }
        }
        #nullable restore

        /// <summary>
        /// Re-applies colors to the already-created frets, optionally remapping which
        /// color index each fret uses. Used by the settings preview to reverse the fret
        /// color order for lefty flip without rebuilding the fret array.
        /// </summary>
        public void RecolorFrets(IFretColorProvider fretColorProvider, Func<int, int> colorIndexRemap = null)
        {
            colorIndexRemap ??= index => index;
            foreach (var (fret, primaryIndex, secondaryIndex) in _fretColorBindings)
            {
                int colorIndex = colorIndexRemap(primaryIndex);
                var primaryColor = fretColorProvider.GetFretColor(colorIndex);
                var primaryInner = fretColorProvider.GetFretInnerColor(colorIndex);
                var primaryParticles = fretColorProvider.GetParticleColor(colorIndex);
                var openParticles = fretColorProvider.GetParticleColor((int) FiveFretGuitarFret.Open);

                if (secondaryIndex != -1)
                {
                    int secondaryColorIndex = colorIndexRemap(secondaryIndex);
                    fret.Initialize(primaryColor, primaryInner, primaryParticles, openParticles,
                        fretColorProvider.GetFretColor(secondaryColorIndex),
                        fretColorProvider.GetFretInnerColor(secondaryColorIndex),
                        fretColorProvider.GetParticleColor(secondaryColorIndex));
                }
                else
                {
                    fret.Initialize(primaryColor, primaryInner, primaryParticles, openParticles);
                }
            }

            foreach (var kickFret in _kickFrets)
            {
                kickFret.Initialize(fretColorProvider.GetFretColor(0));
            }
        }

        internal void SetEliteBeaterColors(EliteDrumsColors colors, bool lefty)
        {
            if (_kickFrets.Count != 2) return;
            _kickFrets[lefty ? 0 : 1].Initialize(colors.KickFret);
            _kickFrets[lefty ? 1 : 0].Initialize(colors.DoubleKickFret);
        }

        // One transform per physical fret. All pad aliases, hit flashes and held
        // animations inherit the same geometry without changing their input binding.
        internal void MirrorPreviewColumns()
        {
            if (_columnFrets == null) return;
            Array.Reverse(_columnFrets);
            foreach (var fret in _columnFrets)
                if (fret != null) fret.localPosition = fret.localPosition.WithX(-fret.localPosition.x);
            _resized = false;
        }

        internal void SetColumnEdges(float[] edges)
        {
            if (_columnFrets == null || (edges == null && !_resized)) return;
            int count = _columnFrets.Length;
            for (int i = 0; i < count; i++)
            {
                float left = edges == null ? (float)i / count : edges[i];
                float right = edges == null ? (float)(i + 1) / count : edges[i + 1];
                var fret = _columnFrets[i];
                if (fret != null && (!_resized || left != _columnEdges[i] || right != _columnEdges[i + 1]))
                {
                    fret.localPosition = fret.localPosition.WithX(((left + right) * .5f - .5f) * _trackWidth);
                    fret.localScale = fret.localScale.WithX((right - left) * _trackWidth * WIDTH_DENOMINATOR / WIDTH_NUMERATOR);
                }
                _columnEdges[i] = left;
            }
            _columnEdges[count] = 1f;
            _resized = edges != null;
        }

        public void SetPressed(int index, bool pressed)
        {
            _frets[index].SetPressed(pressed);
        }

        public void SetPressedSecondary(int index, bool pressed)
        {
            _frets[index].SetPressedSecondary(pressed, pressed ? 1f : 0f);
        }

        public void SetPressedSecondary(int index, bool pressed, float value)
        {
            _frets[index].SetPressedSecondary(pressed, value);
        }

        // Used for frets that can only receive a momentary input rather than being held. This includes all
        // drum frets, as well as the dedicated open lane fret for 5F Guitar (no, holding the strum bar down
        // doesn't count)
        public void SetPressedImpulse(int index, bool pressed, Fret.AnimType animType)
        {
            _frets[index].SetPressedDrum(pressed, animType);
        }

        public void UseBaseSustainAnimation(int index) => _frets[index].UseBaseSustainAnimation();

        public void SetSustained(int index, bool sustained)
        {
            _frets[index].SetSustained(sustained);
        }

        internal IEnumerable<EffectLight> GetHitLights(int index, bool includeSustain)
        {
            if (!_frets.TryGetValue(index, out var fret)) yield break;
            foreach (var light in fret.ThemeBind.HitEffect.EffectLights)
                yield return light;
            if (!includeSustain) yield break;
            foreach (var light in fret.ThemeBind.SustainEffect.EffectLights)
                yield return light;
        }

        public void PlayHitAnimation(int index)
        {
            _frets[index].PlayHitAnimation();
            _frets[index].PlayHitParticles();
        }

        // Runtime observers can verify physical-strike feedback without counting
        // chart-note callbacks (a flam follow-up is not another chart-note hit).
        internal event Action<int> OnColoredHitAnimation;

        public void PlayHitAnimation(int index, System.Drawing.Color effectColor, bool cymbal)
        {
            var fret = _frets[index];
            if (cymbal) fret.PlayCymbalHitAnimation();
            else fret.PlayHitAnimation();
            fret.PlayHitParticles(effectColor);
            OnColoredHitAnimation?.Invoke(index);
        }

        public void PlayCodaHitAnimation(int index)
        {
            if (!_frets.TryGetValue(index, out var fret))
            {
                return;
            }

            fret.PlayHitAnimation();
            fret.PlayHitParticles();
        }

        public void PlayCymbalHitAnimation(int index)
        {
            _frets[index].PlayCymbalHitAnimation();
            _frets[index].PlayHitParticles();
        }

        public void PlayFullWidthHitAnimation()
        {
            foreach (var (_, fret) in _frets)
            {
                fret.PlayHitAnimation();
                fret.PlayFullWidthHitParticles();
            }
        }

        public void PlayMissAnimation(int index)
        {
            if (_frets.ContainsKey(index))
            {
                _frets[index].PlayMissAnimation();
                _frets[index].PlayMissParticles();
            }
        }

        public void PlayMissAnimation(int index, System.Drawing.Color effectColor)
        {
            if (_frets.TryGetValue(index, out var fret))
            {
                fret.PlayMissAnimation();
                fret.PlayMissParticles(effectColor);
            }
        }

        public void PlayFullWidthMissAnimation()
        {
            foreach (var (_, fret) in _frets)
            {
                fret.PlayOpenMissAnimation();
                fret.PlayOpenMissParticles();
            }
        }

        public void PlayKickFretAnimation()
        {
            foreach (var kick in _kickFrets)
            {
                kick.PlayHitAnimation();
            }
        }

        public void ResetAll()
        {
            foreach (var (_, fret) in _frets)
            {
                fret.SetSustained(false);
                fret.SetBreMode(false);
            }
        }

        public void UpdateAccentColorState(int fretIndex, bool shouldWhiten)
        {
            if (shouldWhiten)
            {
                _frets[fretIndex].WhitenFretColor();
            }
            else
            {
                _frets[fretIndex].RestoreFretColor();
            }
        }

        public void SetFretColorPulse(int fretIndex, bool pulse, float duration)
        {
            _pulseDuration = duration;

            if (pulse)
            {
                _pulsingFrets.Add(fretIndex);
            }
            else
            {
                _pulsingFrets.Remove(fretIndex);
            }
        }

        public void PulseFretColors()
        {
            foreach (var fretIndex in _frets.Keys)
            {
                if (!_pulsingFrets.Contains(fretIndex) || _activeFrets.Contains(fretIndex))
                {
                    continue;
                }

                _frets[fretIndex].FadeColor(_pulseDuration, true, false);
            }
        }

        public void UpdateFretActiveState(List<int> newActiveFrets)
        {
            foreach (var fretIndex in _frets.Keys)
            {
                if (_activeFrets.Contains(fretIndex) != newActiveFrets.Contains(fretIndex))
                {
                    if (newActiveFrets.Contains(fretIndex))
                    {
                        _frets[fretIndex].ResetColor(true);
                        _activeFrets.Add(fretIndex);
                    }
                    else
                    {
                        _frets[fretIndex].DimColor(true);
                        _activeFrets.Remove(fretIndex);
                    }
                }
            }
        }

        public void SetBreMode(bool breMode)
        {
            foreach (var (_, fret) in _frets)
            {
                fret.SetBreMode(breMode);
            }
        }
    }
}
