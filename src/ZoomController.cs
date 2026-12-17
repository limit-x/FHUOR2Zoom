using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace FHUOR2Zoom
{
    /// <summary>
    /// Zoom controller for Five Hearts Under One Roof season 2 (IL2CPP, Unity VideoPlayer +
    /// RenderTexture + RawImage). Only changes RawImage.uvRect; layout, subtitles and game scripts
    /// are untouched. Runs from a Harmony postfix on EventSystem.Update (no custom MonoBehaviour).
    /// </summary>
    internal sealed class ZoomController
    {
        private sealed class RawEntry
        {
            public RawImage Raw;
            public int InstanceId;
            public string Hierarchy;
            public string CanvasInfo;
            public int CanvasId;
            public bool Eligible;
            public bool LoggedEligible;
            public int LastTextureId = -1;
            public string MediaKey = string.Empty;
            public string MediaDesc = string.Empty;
            public bool IsVideoTarget;
            public int TextureWidth;
            public int TextureHeight;
            public string TextureName = string.Empty;
        }

        private sealed class VideoTarget
        {
            public VideoPlayer Player;
            public RenderTexture Texture;
            public string Key = string.Empty;
            public string Desc = string.Empty;
        }

        private sealed class ZoomState
        {
            public int InstanceId;
            public RawImage Raw;
            public string Hierarchy;
            public Rect BaseUv;
            public float Zoom = 1f;
            public float CenterX = 0.5f;
            public float CenterY = 0.5f;
            public string MediaKey = string.Empty;
            public string MediaDesc = string.Empty;
        }

        private const float Eps = 0.0001f;

        private readonly ZoomLog _log;
        private readonly Dictionary<int, RawEntry> _entries = new Dictionary<int, RawEntry>();
        private readonly Dictionary<int, RawEntry> _previousEntries = new Dictionary<int, RawEntry>();
        private readonly Dictionary<int, ZoomState> _states = new Dictionary<int, ZoomState>();
        private readonly Dictionary<int, Button> _suppressedButtons = new Dictionary<int, Button>();
        private readonly Dictionary<int, string> _videoLogged = new Dictionary<int, string>();

        private float _nextScan;
        private int _lastFrame = -1;
        private float _nextError;
        private float _nextBoundaryLog;
        private bool _ineligibleWarned;
        private bool _guardDirty;

        private bool _dragActive;
        private int _dragInstanceId = -1;
        private bool _dragMoved;
        private float _dragLastLocalX;
        private float _dragLastLocalY;

        public bool Enabled = true;
        public float ZoomStep = 1.15f;
        public float MaxZoom = 4f;
        public bool RightClickReset = true;
        public bool ResetOnMediaChange = true;
        public bool LeftDragPan = true;
        public bool SuppressClickWhenZoomed = true;
        public bool Verbose = true;

        public ZoomController(ZoomLog log)
        {
            _log = log;
        }

        public void ReportError(Exception ex)
        {
            float now = Time.unscaledTime;
            if (now >= _nextError)
            {
                _nextError = now + 5f;
                _log.Error("Tick exception: " + ex);
            }
        }

        public void Shutdown()
        {
            try
            {
                RestoreAllStates("plugin shutdown");
                RestoreSuppressedButtons("plugin shutdown");
            }
            catch (Exception ex)
            {
                _log.Error("Shutdown error: " + ex);
            }
        }

        public void Tick()
        {
            int frame = Time.frameCount;
            if (frame == _lastFrame)
            {
                return;
            }
            _lastFrame = frame;
            float now = Time.unscaledTime;

            if (now >= _nextScan)
            {
                _nextScan = now + 0.25f;
                Scan();
            }

            if (!Enabled && _states.Count > 0)
            {
                RestoreAllStates("config disabled");
            }

            CleanupStates();

            if (Enabled)
            {
                HandleInput(now);
                HandleDrag();
            }
            else if (_dragActive)
            {
                EndDrag("config disabled");
            }

            ApplyStates();

            if (_guardDirty || _suppressedButtons.Count > 0)
            {
                UpdateClickGuard();
            }
        }

        // ---------- discovery ----------

        private void Scan()
        {
            Dictionary<int, VideoTarget> targets = ScanVideos();
            ScanRawImages(targets);
        }

        private Dictionary<int, VideoTarget> ScanVideos()
        {
            Dictionary<int, VideoTarget> map = new Dictionary<int, VideoTarget>();
            try
            {
                var players = UnityEngine.Object.FindObjectsOfType<VideoPlayer>();
                if (players == null)
                {
                    return map;
                }
                for (int i = 0; i < players.Length; i++)
                {
                    VideoPlayer vp = players[i];
                    if (vp == null)
                    {
                        continue;
                    }
                    bool active = false;
                    try { active = vp.gameObject != null && vp.gameObject.activeInHierarchy; } catch { }
                    RenderTexture rt = null;
                    try { rt = vp.targetTexture; } catch { }
                    if (!active || rt == null)
                    {
                        int vid = 0;
                        try { vid = vp.GetInstanceID(); } catch { }
                        string idle = "noTarget";
                        string prev;
                        if (vid != 0 && (!_videoLogged.TryGetValue(vid, out prev) || prev != idle))
                        {
                            _videoLogged[vid] = idle;
                            _log.Info("[video] VideoPlayer '" + BuildHierarchy(vp.transform) + "' has no active targetTexture.");
                        }
                        continue;
                    }

                    VideoTarget t = new VideoTarget();
                    t.Player = vp;
                    t.Texture = rt;
                    string clipName = null;
                    int clipId = 0;
                    try
                    {
                        VideoClip clip = vp.clip;
                        if (clip != null)
                        {
                            clipName = clip.name;
                            clipId = clip.GetInstanceID();
                        }
                    }
                    catch { }
                    string url = string.Empty;
                    try { url = vp.url ?? string.Empty; } catch { }
                    int rtId = rt.GetInstanceID();
                    if (!string.IsNullOrEmpty(clipName))
                    {
                        t.Key = "clip:" + clipId + ":" + clipName + "@" + rtId;
                        t.Desc = clipName;
                    }
                    else if (!string.IsNullOrEmpty(url))
                    {
                        t.Key = "url:" + url + "@" + rtId;
                        t.Desc = url;
                    }
                    else
                    {
                        t.Key = "pending@" + rtId;
                        t.Desc = "(preparing)";
                    }
                    map[rtId] = t;

                    int id = vp.GetInstanceID();
                    string prev2;
                    if (!_videoLogged.TryGetValue(id, out prev2) || prev2 != t.Key)
                    {
                        _videoLogged[id] = t.Key;
                        _log.Info("[video] '" + BuildHierarchy(vp.transform) + "' targetTexture='" + rt.name + "' " +
                                  rt.width + "x" + rt.height + " id=" + rtId +
                                  " clip='" + (clipName ?? "") + "' url='" + url + "' mediaKey='" + t.Key + "'");
                    }
                }
            }
            catch (Exception ex)
            {
                _log.Warn("ScanVideos failed: " + ex.Message);
            }
            return map;
        }

        private void ScanRawImages(Dictionary<int, VideoTarget> targets)
        {
            try
            {
                var images = UnityEngine.Object.FindObjectsOfType<RawImage>();
                _previousEntries.Clear();
                foreach (KeyValuePair<int, RawEntry> kv in _entries)
                {
                    _previousEntries[kv.Key] = kv.Value;
                }
                _entries.Clear();

                if (images == null)
                {
                    return;
                }

                for (int i = 0; i < images.Length; i++)
                {
                    RawImage raw = images[i];
                    if (raw == null)
                    {
                        continue;
                    }
                    int id = 0;
                    try { id = raw.GetInstanceID(); } catch { continue; }
                    RawEntry e;
                    if (!_entries.TryGetValue(id, out e))
                    {
                        _previousEntries.TryGetValue(id, out e);
                    }
                    if (e == null)
                    {
                        e = new RawEntry();
                        e.InstanceId = id;
                        e.Hierarchy = BuildHierarchy(raw.transform);
                        e.CanvasInfo = DescribeCanvas(raw);
                    }
                    e.Raw = raw;

                    bool active = false;
                    bool enabled = false;
                    try
                    {
                        active = raw.gameObject != null && raw.gameObject.activeInHierarchy;
                        enabled = raw.enabled;
                    }
                    catch { }

                    int texId = 0;
                    int texW = 0;
                    int texH = 0;
                    string texName = string.Empty;
                    bool texOk = false;
                    try
                    {
                        Texture tex = raw.texture;
                        if (tex != null)
                        {
                            texOk = true;
                            texId = tex.GetInstanceID();
                            texW = tex.width;
                            texH = tex.height;
                            texName = tex.name ?? string.Empty;
                        }
                    }
                    catch { }

                    VideoTarget target = null;
                    if (texOk)
                    {
                        targets.TryGetValue(texId, out target);
                    }
                    e.IsVideoTarget = target != null;
                    if (target != null)
                    {
                        e.MediaKey = target.Key;
                        e.MediaDesc = target.Desc;
                    }
                    else
                    {
                        e.MediaKey = string.Empty;
                        e.MediaDesc = string.Empty;
                    }
                    e.TextureWidth = texW;
                    e.TextureHeight = texH;
                    e.TextureName = texName;

                    RectTransform rtf = GetRectTransform(raw);
                    float area = 0f;
                    if (rtf != null)
                    {
                        Rect r = rtf.rect;
                        area = Mathf.Abs(r.width * r.height);
                    }
                    bool eligible = active && enabled && target != null && texOk &&
                                    texW > 0 && texH > 0 && area > 0f;
                    e.Eligible = eligible;

                    Canvas canvas = null;
                    try { canvas = raw.GetComponentInParent<Canvas>(); } catch { }
                    e.CanvasId = canvas != null ? canvas.GetInstanceID() : 0;

                    if (texOk && (!e.LastTextureId.Equals(texId) || e.LastTextureId == -1))
                    {
                        if (e.LastTextureId != texId)
                        {
                            e.LastTextureId = texId;
                            string uvStr = FmtRect(GetUv(raw));
                            bool raycast = false;
                            try { raycast = raw.raycastTarget; } catch { }
                            _log.Info("[display] RawImage '" + e.Hierarchy + "' " +
                                      "texture=" + texName + " " + texW + "x" + texH +
                                      " id=" + texId +
                                      " isVideoTarget=" + e.IsVideoTarget +
                                      " uv=" + uvStr +
                                      " raycastTarget=" + raycast +
                                      " " + DescribeTransform(raw) +
                                      " canvas={" + e.CanvasInfo + "}");
                        }
                    }

                    if (eligible != e.LoggedEligible)
                    {
                        e.LoggedEligible = eligible;
                        _log.Info("[display] '" + e.Hierarchy + "' eligible=" + eligible +
                                  " active=" + active +
                                  " enabled=" + enabled +
                                  " isVideoTarget=" + e.IsVideoTarget +
                                  " texture=" + (texOk ? (texName + " " + texW + "x" + texH) : "null") +
                                  " media='" + (e.MediaDesc ?? "") + "'" +
                                  " area=" + area.ToString("0"));
                    }

                    _entries[id] = e;
                }

                foreach (KeyValuePair<int, RawEntry> kv in _previousEntries)
                {
                    if (!_entries.ContainsKey(kv.Key))
                    {
                        _log.Info("[display] removed/inactive RawImage '" + kv.Value.Hierarchy + "'");
                    }
                }

                if (!_ineligibleWarned && _entries.Count > 0)
                {
                    bool anyEligible = false;
                    foreach (KeyValuePair<int, RawEntry> kv in _entries)
                    {
                        if (kv.Value.Eligible)
                        {
                            anyEligible = true;
                            break;
                        }
                    }
                    if (!anyEligible)
                    {
                        _ineligibleWarned = true;
                        _log.Warn("RawImage components exist but none is bound to a VideoPlayer targetTexture yet; waiting.");
                    }
                }
            }
            catch (Exception ex)
            {
                _log.Warn("ScanRawImages failed: " + ex.Message);
            }
        }

        // ---------- input ----------

        private RawEntry SelectTarget(Vector3 mouse)
        {
            RawEntry bestContaining = null;
            float bestContainingArea = -1f;
            RawEntry bestAny = null;
            float bestAnyArea = -1f;
            foreach (KeyValuePair<int, RawEntry> kv in _entries)
            {
                RawEntry e = kv.Value;
                if (!e.Eligible || e.Raw == null)
                {
                    continue;
                }
                RectTransform rt = GetRectTransform(e.Raw);
                Rect r = rt != null ? rt.rect : new Rect(0f, 0f, 1f, 1f);
                float area = Mathf.Abs(r.width * r.height);
                if (area > bestAnyArea)
                {
                    bestAnyArea = area;
                    bestAny = e;
                }
                if (area > bestContainingArea && IsPointerInside(e.Raw, mouse))
                {
                    bestContainingArea = area;
                    bestContaining = e;
                }
            }
            return bestContaining ?? bestAny;
        }

        private static bool IsPointerInside(RawImage raw, Vector3 mouse)
        {
            RectTransform rt = GetRectTransform(raw);
            if (rt == null)
            {
                return false;
            }
            try
            {
                Camera cam = GetCanvasCamera(raw);
                return RectTransformUtility.RectangleContainsScreenPoint(rt, new Vector2(mouse.x, mouse.y), cam);
            }
            catch
            {
                return false;
            }
        }

        private static Camera GetCanvasCamera(Component comp)
        {
            try
            {
                Canvas canvas = comp.GetComponentInParent<Canvas>();
                if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    return null;
                }
                return canvas.worldCamera;
            }
            catch
            {
                return null;
            }
        }

        private void HandleInput(float now)
        {
            float wheel = 0f;
            bool rmbDown = false;
            try
            {
                wheel = Input.mouseScrollDelta.y;
                if (RightClickReset)
                {
                    rmbDown = Input.GetMouseButtonDown(1);
                }
            }
            catch (Exception ex)
            {
                _log.Warn("Legacy Input unavailable (" + ex.GetType().Name + ": " + ex.Message + "); zoom input disabled.");
                Enabled = false;
                return;
            }

            if (Mathf.Abs(wheel) < 0.001f && !rmbDown)
            {
                return;
            }

            Vector3 mouse = Input.mousePosition;
            RawEntry target = SelectTarget(mouse);
            if (target == null)
            {
                if (Verbose && Mathf.Abs(wheel) >= 0.001f && now >= _nextBoundaryLog)
                {
                    _nextBoundaryLog = now + 5f;
                    _log.Verbose("Wheel input ignored: no eligible RawImage with a VideoPlayer texture.");
                }
                return;
            }

            ZoomState state;
            if (!_states.TryGetValue(target.InstanceId, out state))
            {
                if (rmbDown)
                {
                    return;
                }
                state = CreateState(target);
            }

            if (rmbDown)
            {
                RemoveState(target, state, "right-click reset");
                return;
            }

            if (Mathf.Abs(wheel) < 0.001f)
            {
                return;
            }

            RectTransform rt = GetRectTransform(target.Raw);
            if (rt == null)
            {
                return;
            }
            Rect rect = rt.rect;
            if (rect.width <= Eps || rect.height <= Eps)
            {
                return;
            }

            float fx = 0.5f;
            float fy = 0.5f;
            Vector2 localMouse;
            Camera cam = GetCanvasCamera(target.Raw);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, new Vector2(mouse.x, mouse.y), cam, out localMouse))
            {
                float nx = (localMouse.x - rect.x) / rect.width;
                float ny = (localMouse.y - rect.y) / rect.height;
                if (nx >= 0f && nx <= 1f && ny >= 0f && ny <= 1f)
                {
                    fx = nx;
                    fy = ny;
                }
            }

            Rect current = ComputeWindow(state.BaseUv, state.Zoom, state.CenterX, state.CenterY);
            float qx = current.x + fx * current.width;
            float qy = current.y + fy * current.height;

            float dir = wheel > 0f ? 1f : -1f;
            float oldZoom = state.Zoom;
            float newZoom = Mathf.Clamp(oldZoom * (dir > 0f ? ZoomStep : 1f / ZoomStep), 1f, MaxZoom);
            if (Mathf.Abs(newZoom - oldZoom) < Eps)
            {
                if (Verbose && now >= _nextBoundaryLog)
                {
                    _nextBoundaryLog = now + 1f;
                    _log.Verbose("Zoom limit reached: " + oldZoom.ToString("0.00") + "x (min=1 max=" + MaxZoom.ToString("0.00") + ")");
                }
                return;
            }

            float w2 = state.BaseUv.width / newZoom;
            float h2 = state.BaseUv.height / newZoom;
            float cx = qx + (0.5f - fx) * w2;
            float cy = qy + (0.5f - fy) * h2;
            cx = Mathf.Clamp(cx, state.BaseUv.x + w2 * 0.5f, state.BaseUv.x + state.BaseUv.width - w2 * 0.5f);
            cy = Mathf.Clamp(cy, state.BaseUv.y + h2 * 0.5f, state.BaseUv.y + state.BaseUv.height - h2 * 0.5f);

            state.Zoom = newZoom;
            state.CenterX = cx;
            state.CenterY = cy;

            Rect window = ComputeWindow(state.BaseUv, newZoom, cx, cy);
            SetUv(target.Raw, window);
            _guardDirty = true;

            _log.Info("zoom " + oldZoom.ToString("0.00") + "x -> " + newZoom.ToString("0.00") + "x" +
                      " anchor=(" + fx.ToString("0.00") + "," + fy.ToString("0.00") + ")" +
                      " window=(" + FmtRect(window) + ")" +
                      " baseUv=(" + FmtRect(state.BaseUv) + ")" +
                      " media='" + (state.MediaDesc ?? "") + "'" +
                      " target='" + target.Hierarchy + "'");

            if (newZoom <= 1f + Eps)
            {
                RemoveState(target, state, "zoomed back to 1x");
            }
        }

        private void HandleDrag()
        {
            if (!LeftDragPan)
            {
                if (_dragActive)
                {
                    EndDrag("drag-pan disabled");
                }
                return;
            }

            bool held;
            try
            {
                held = Input.GetMouseButton(0);
            }
            catch
            {
                return;
            }

            if (!held)
            {
                if (_dragActive)
                {
                    EndDrag("released");
                }
                return;
            }

            if (!_dragActive)
            {
                bool down;
                try
                {
                    down = Input.GetMouseButtonDown(0);
                }
                catch
                {
                    return;
                }
                if (!down)
                {
                    return;
                }
                Vector3 mouseDown = Input.mousePosition;
                RawEntry target = SelectTarget(mouseDown);
                if (target == null || !IsPointerInside(target.Raw, mouseDown))
                {
                    return;
                }
                ZoomState st;
                if (!_states.TryGetValue(target.InstanceId, out st) || st.Zoom <= 1f + Eps)
                {
                    return;
                }
                RectTransform rt = GetRectTransform(target.Raw);
                if (rt == null)
                {
                    return;
                }
                Vector2 local;
                Camera cam = GetCanvasCamera(target.Raw);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, new Vector2(mouseDown.x, mouseDown.y), cam, out local))
                {
                    return;
                }
                _dragActive = true;
                _dragInstanceId = target.InstanceId;
                _dragMoved = false;
                _dragLastLocalX = local.x;
                _dragLastLocalY = local.y;
                return;
            }

            RawEntry entry;
            if (!_entries.TryGetValue(_dragInstanceId, out entry) || !entry.Eligible)
            {
                EndDrag("zoom target lost");
                return;
            }
            ZoomState state;
            if (!_states.TryGetValue(_dragInstanceId, out state) || state.Zoom <= 1f + Eps)
            {
                EndDrag("zoom back to 1x");
                return;
            }
            RectTransform rt2 = GetRectTransform(entry.Raw);
            if (rt2 == null)
            {
                EndDrag("target transform lost");
                return;
            }
            Rect rect = rt2.rect;
            if (rect.width <= Eps || rect.height <= Eps)
            {
                return;
            }
            Vector3 mouseNow = Input.mousePosition;
            Vector2 localNow;
            Camera cam2 = GetCanvasCamera(entry.Raw);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt2, new Vector2(mouseNow.x, mouseNow.y), cam2, out localNow))
            {
                return;
            }
            float dx = localNow.x - _dragLastLocalX;
            float dy = localNow.y - _dragLastLocalY;
            _dragLastLocalX = localNow.x;
            _dragLastLocalY = localNow.y;
            if (Mathf.Abs(dx) < 1e-5f && Mathf.Abs(dy) < 1e-5f)
            {
                return;
            }

            Rect window = ComputeWindow(state.BaseUv, state.Zoom, state.CenterX, state.CenterY);
            float w = window.width;
            float h = window.height;
            float cx = state.CenterX - dx / rect.width * w;
            float cy = state.CenterY - dy / rect.height * h;
            cx = Mathf.Clamp(cx, state.BaseUv.x + w * 0.5f, state.BaseUv.x + state.BaseUv.width - w * 0.5f);
            cy = Mathf.Clamp(cy, state.BaseUv.y + h * 0.5f, state.BaseUv.y + state.BaseUv.height - h * 0.5f);

            if (!_dragMoved)
            {
                _dragMoved = true;
                _log.Info("drag start target='" + entry.Hierarchy + "' zoom=" + state.Zoom.ToString("0.00") + "x" +
                          " center=(" + state.CenterX.ToString("0.000") + "," + state.CenterY.ToString("0.000") + ")");
            }

            if (Mathf.Abs(cx - state.CenterX) > 1e-6f || Mathf.Abs(cy - state.CenterY) > 1e-6f)
            {
                state.CenterX = cx;
                state.CenterY = cy;
                Rect win = ComputeWindow(state.BaseUv, state.Zoom, cx, cy);
                SetUv(entry.Raw, win);
            }
        }

        private void EndDrag(string reason)
        {
            if (!_dragActive)
            {
                return;
            }
            ZoomState st;
            bool hasState = _states.TryGetValue(_dragInstanceId, out st);
            bool moved = _dragMoved;
            _dragActive = false;
            _dragMoved = false;
            _dragInstanceId = -1;
            if (hasState && moved)
            {
                _log.Info("drag end (" + reason + ") zoom=" + st.Zoom.ToString("0.00") + "x center=(" +
                          st.CenterX.ToString("0.000") + "," + st.CenterY.ToString("0.000") + ")");
            }
            else if (Verbose)
            {
                _log.Verbose("drag end (" + reason + ")" + (moved ? "" : " without movement"));
            }
        }

        // ---------- state management ----------

        private ZoomState CreateState(RawEntry target)
        {
            ZoomState st = new ZoomState();
            st.InstanceId = target.InstanceId;
            st.Raw = target.Raw;
            st.Hierarchy = target.Hierarchy;
            st.BaseUv = GetUv(target.Raw);
            st.MediaKey = target.MediaKey;
            st.MediaDesc = target.MediaDesc;
            st.Zoom = 1f;
            st.CenterX = st.BaseUv.x + st.BaseUv.width * 0.5f;
            st.CenterY = st.BaseUv.y + st.BaseUv.height * 0.5f;
            _states[target.InstanceId] = st;
            _log.Info("zoom session start target='" + st.Hierarchy + "' baseUv=(" + FmtRect(st.BaseUv) + ")" +
                      " media='" + (st.MediaDesc ?? "") + "'");
            if (Mathf.Abs(st.BaseUv.x) > 0.001f || Mathf.Abs(st.BaseUv.y) > 0.001f ||
                Mathf.Abs(st.BaseUv.width - 1f) > 0.001f || Mathf.Abs(st.BaseUv.height - 1f) > 0.001f)
            {
                _log.Warn("RawImage base uvRect is not (0,0,1,1): (" + FmtRect(st.BaseUv) +
                          "); zoom math assumes this base rect and will restore it on reset.");
            }
            return st;
        }

        private void CleanupStates()
        {
            if (_states.Count == 0)
            {
                return;
            }
            List<int> keys = new List<int>(_states.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                ZoomState st;
                if (!_states.TryGetValue(keys[i], out st))
                {
                    continue;
                }
                RawEntry e;
                bool hasEntry = _entries.TryGetValue(st.InstanceId, out e);
                if (!hasEntry || e.Raw == null)
                {
                    try
                    {
                        if (st.Raw != null)
                        {
                            SetUv(st.Raw, st.BaseUv);
                            _log.Info("zoom state dropped (display gone/inactive) target='" + st.Hierarchy + "' restored base uv");
                        }
                    }
                    catch (Exception ex)
                    {
                        _log.Verbose("restore on disappeared display failed: " + ex.Message);
                    }
                    _states.Remove(st.InstanceId);
                    _guardDirty = true;
                    continue;
                }
                if (!e.Eligible)
                {
                    RemoveState(e, st, "display no longer active video target");
                    continue;
                }
                if (ResetOnMediaChange && !string.IsNullOrEmpty(st.MediaKey) &&
                    !string.Equals(st.MediaKey, e.MediaKey, StringComparison.Ordinal))
                {
                    RemoveState(e, st, "media changed '" + st.MediaDesc + "' -> '" + e.MediaDesc + "'");
                }
            }
        }

        private void ApplyStates()
        {
            if (_states.Count == 0)
            {
                return;
            }
            foreach (KeyValuePair<int, ZoomState> kv in _states)
            {
                ZoomState st = kv.Value;
                RawEntry e;
                if (!_entries.TryGetValue(kv.Key, out e) || !e.Eligible || e.Raw == null)
                {
                    continue;
                }
                Rect win = ComputeWindow(st.BaseUv, st.Zoom, st.CenterX, st.CenterY);
                if (!ApproxEqual(GetUv(e.Raw), win))
                {
                    SetUv(e.Raw, win);
                }
            }
        }

        private void RemoveState(RawEntry e, ZoomState st, string reason)
        {
            try
            {
                RawImage raw = e != null && e.Raw != null ? e.Raw : st.Raw;
                if (raw != null)
                {
                    SetUv(raw, st.BaseUv);
                }
            }
            catch (Exception ex)
            {
                _log.Verbose("Restore uvRect failed: " + ex.Message);
            }
            _states.Remove(st.InstanceId);
            if (_dragActive && _dragInstanceId == st.InstanceId)
            {
                _dragActive = false;
                _dragMoved = false;
                _dragInstanceId = -1;
            }
            _guardDirty = true;
            _log.Info("zoom reset to 1.00x (" + reason + ")" +
                      " target='" + (e != null ? e.Hierarchy : st.Hierarchy) + "'" +
                      " restoredUv=(" + FmtRect(st.BaseUv) + ")");
        }

        private void RestoreAllStates(string reason)
        {
            if (_states.Count == 0)
            {
                return;
            }
            List<int> keys = new List<int>(_states.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                ZoomState st;
                if (!_states.TryGetValue(keys[i], out st))
                {
                    continue;
                }
                RawEntry e;
                _entries.TryGetValue(keys[i], out e);
                RemoveState(e, st, reason);
            }
        }

        private bool IsAnyZoomed()
        {
            foreach (KeyValuePair<int, ZoomState> kv in _states)
            {
                if (kv.Value != null && kv.Value.Zoom > 1f + Eps)
                {
                    return true;
                }
            }
            return false;
        }

        // ---------- click guard ----------

        private void UpdateClickGuard()
        {
            _guardDirty = false;
            bool shouldSuppress = SuppressClickWhenZoomed && Enabled && IsAnyZoomed();
            if (!shouldSuppress)
            {
                RestoreSuppressedButtons("zoom reset / disabled");
                return;
            }

            try
            {
                var buttons = UnityEngine.Object.FindObjectsOfType<Button>();
                if (buttons == null)
                {
                    return;
                }
                for (int i = 0; i < buttons.Length; i++)
                {
                    Button b = buttons[i];
                    if (b == null)
                    {
                        continue;
                    }
                    bool active = false;
                    bool enabled = false;
                    try
                    {
                        active = b.gameObject != null && b.gameObject.activeInHierarchy;
                        enabled = b.enabled;
                    }
                    catch { continue; }
                    if (!active || !enabled)
                    {
                        continue;
                    }
                    int bid = 0;
                    try { bid = b.GetInstanceID(); } catch { continue; }
                    if (_suppressedButtons.ContainsKey(bid))
                    {
                        continue;
                    }
                    Canvas bc = null;
                    try { bc = b.GetComponentInParent<Canvas>(); } catch { }
                    if (bc == null)
                    {
                        continue;
                    }
                    int bidCanvas = bc.GetInstanceID();

                    bool matchesZoomedCanvas = false;
                    foreach (KeyValuePair<int, ZoomState> kv in _states)
                    {
                        ZoomState st = kv.Value;
                        if (st.Zoom <= 1f + Eps)
                        {
                            continue;
                        }
                        RawEntry e;
                        if (_entries.TryGetValue(kv.Key, out e) && e.CanvasId == bidCanvas)
                        {
                            matchesZoomedCanvas = true;
                            break;
                        }
                    }
                    if (!matchesZoomedCanvas)
                    {
                        continue;
                    }
                    if (!IsFullCanvasButton(b, bc))
                    {
                        continue;
                    }
                    try
                    {
                        b.enabled = false;
                        _suppressedButtons[bid] = b;
                        _log.Info("click-guard: disabled full-screen Button '" + BuildHierarchy(b.transform) + "' (zoom active)");
                    }
                    catch (Exception ex)
                    {
                        _log.Verbose("click-guard: disable failed: " + ex.Message);
                    }
                }

                if (_suppressedButtons.Count > 0)
                {
                    List<int> dead = null;
                    foreach (KeyValuePair<int, Button> kv in _suppressedButtons)
                    {
                        if (kv.Value == null)
                        {
                            if (dead == null) dead = new List<int>();
                            dead.Add(kv.Key);
                        }
                    }
                    if (dead != null)
                    {
                        for (int i = 0; i < dead.Count; i++) _suppressedButtons.Remove(dead[i]);
                    }
                }
            }
            catch (Exception ex)
            {
                if (Verbose)
                {
                    _log.Verbose("click-guard scan failed: " + ex.Message);
                }
            }
        }

        private void RestoreSuppressedButtons(string reason)
        {
            if (_suppressedButtons.Count == 0)
            {
                return;
            }
            int restored = 0;
            foreach (KeyValuePair<int, Button> kv in _suppressedButtons)
            {
                try
                {
                    if (kv.Value != null)
                    {
                        kv.Value.enabled = true;
                        restored++;
                        if (Verbose)
                        {
                            _log.Info("click-guard: restored Button '" + BuildHierarchy(kv.Value.transform) + "' (" + reason + ")");
                        }
                    }
                }
                catch
                {
                }
            }
            _suppressedButtons.Clear();
            if (restored > 0 && !Verbose)
            {
                _log.Info("click-guard: restored " + restored + " Button(s) (" + reason + ")");
            }
        }

        private static bool IsFullCanvasButton(Button b, Canvas canvas)
        {
            RectTransform br = GetRectTransform(b);
            RectTransform cr = GetRectTransform(canvas);
            if (br == null || cr == null)
            {
                return false;
            }
            try
            {
                Vector2 amin = br.anchorMin;
                Vector2 amax = br.anchorMax;
                bool fullStretch = amin.x <= 0.01f && amin.y <= 0.01f && amax.x >= 0.99f && amax.y >= 0.99f;
                if (fullStretch)
                {
                    return true;
                }
                Rect r = br.rect;
                Rect c = cr.rect;
                if (c.width <= 0f || c.height <= 0f)
                {
                    return false;
                }
                return r.width >= c.width * 0.85f && r.height >= c.height * 0.85f;
            }
            catch
            {
                return false;
            }
        }

        // ---------- uv math ----------

        private static Rect ComputeWindow(Rect e0, float zoom, float cx, float cy)
        {
            if (zoom < 1f)
            {
                zoom = 1f;
            }
            float w = e0.width / zoom;
            float h = e0.height / zoom;
            float x = Mathf.Clamp(cx - w * 0.5f, e0.x, e0.x + e0.width - w);
            float y = Mathf.Clamp(cy - h * 0.5f, e0.y, e0.y + e0.height - h);
            return new Rect(x, y, w, h);
        }

        private static Rect GetUv(RawImage raw)
        {
            try
            {
                return raw != null ? raw.uvRect : new Rect(0f, 0f, 1f, 1f);
            }
            catch
            {
                return new Rect(0f, 0f, 1f, 1f);
            }
        }

        private void SetUv(RawImage raw, Rect uv)
        {
            try
            {
                if (raw != null && !ApproxEqual(raw.uvRect, uv))
                {
                    raw.uvRect = uv;
                }
            }
            catch (Exception ex)
            {
                _log.Verbose("SetUv failed: " + ex.Message);
            }
        }

        private static RectTransform GetRectTransform(Component comp)
        {
            if (comp == null)
            {
                return null;
            }
            try
            {
                Transform tr = comp.transform;
                if (tr == null)
                {
                    return null;
                }
                return tr.TryCast<RectTransform>();
            }
            catch
            {
                return null;
            }
        }

        // ---------- logging helpers ----------

        private static bool ApproxEqual(Rect a, Rect b)
        {
            return Mathf.Abs(a.x - b.x) < 1e-5f && Mathf.Abs(a.y - b.y) < 1e-5f &&
                   Mathf.Abs(a.width - b.width) < 1e-5f && Mathf.Abs(a.height - b.height) < 1e-5f;
        }

        private static string FmtRect(Rect r)
        {
            return r.x.ToString("0.000") + "," + r.y.ToString("0.000") + "," +
                   r.width.ToString("0.000") + "," + r.height.ToString("0.000");
        }

        private static string BuildHierarchy(Transform t)
        {
            List<string> parts = new List<string>();
            int guard = 0;
            while (t != null && guard++ < 64)
            {
                string n = null;
                try { n = t.name; } catch { }
                if (string.IsNullOrEmpty(n))
                {
                    n = "(unnamed)";
                }
                parts.Add(n);
                try { t = t.parent; } catch { break; }
            }
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        private static string DescribeTransform(RawImage raw)
        {
            try
            {
                RectTransform rt = GetRectTransform(raw);
                if (rt == null)
                {
                    return "rectTransform=null";
                }
                Rect r = rt.rect;
                Vector2 p = rt.pivot;
                Vector2 amin = rt.anchorMin;
                Vector2 amax = rt.anchorMax;
                Vector3 ls = rt.lossyScale;
                return "rect=(" + r.x.ToString("0.0") + "," + r.y.ToString("0.0") + "," + r.width.ToString("0.0") + "," + r.height.ToString("0.0") + ")" +
                       " pivot=(" + p.x.ToString("0.00") + "," + p.y.ToString("0.00") + ")" +
                       " anchors=(" + amin.x.ToString("0.00") + "," + amin.y.ToString("0.00") + ")-(" + amax.x.ToString("0.00") + "," + amax.y.ToString("0.00") + ")" +
                       " lossyScale=(" + ls.x.ToString("0.00") + "," + ls.y.ToString("0.00") + ")";
            }
            catch (Exception ex)
            {
                return "transformInfoError=" + ex.Message;
            }
        }

        private static string DescribeCanvas(RawImage raw)
        {
            try
            {
                Canvas c = raw.GetComponentInParent<Canvas>();
                if (c == null)
                {
                    return "none";
                }
                Camera cam = c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
                return "name=" + c.name +
                       " mode=" + c.renderMode +
                       " camera=" + (cam != null ? cam.name : "null") +
                       " sortingOrder=" + c.sortingOrder;
            }
            catch (Exception ex)
            {
                return "error:" + ex.Message;
            }
        }
    }
}
