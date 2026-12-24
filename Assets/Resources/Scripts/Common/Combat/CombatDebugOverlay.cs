using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Game-view оверлей отладочных меток боёвки: попадания, точка прицеливания,
/// конец оси клинка. Самоинициализируется, в сцене ничего назначать не нужно.
/// </summary>
public class CombatDebugOverlay : MonoBehaviour
{
    private static CombatDebugOverlay _instance;
    private IPlayerCombatService _playerCombatService => ServiceLocator.Instance.GetService<IPlayerCombatService>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        if (_instance != null) return;
        var go = new GameObject("CombatDebugOverlay");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<CombatDebugOverlay>();
    }

    private Texture2D _dot;
    private GUIStyle _labelStyle;
    private readonly List<CombatDebugMarkers.Marker> _frameMarkers = new List<CombatDebugMarkers.Marker>(80);

    private void Update()
    {
        CombatDebugMarkers.Prune();
    }

    private void OnGUI()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        EnsureAssets();
        _frameMarkers.Clear();
        _frameMarkers.AddRange(CombatDebugMarkers.Hits);
        _frameMarkers.AddRange(CombatDebugMarkers.Persistent.Values);
        if (_frameMarkers.Count == 0) return;

        float size = 22f;
        foreach (var m in _frameMarkers)
        {
            Vector3 sp = cam.WorldToScreenPoint(m.Pos);
            if (sp.z < 0f) continue; // за камерой

            Rect r = new Rect(sp.x - size * 0.5f, Screen.height - sp.y - size * 0.5f, size, size);
            GUI.color = m.Color;
            GUI.DrawTexture(r, _dot);

            if (!string.IsNullOrEmpty(m.Label))
            {
                GUI.color = Color.white;
                GUI.Label(new Rect(r.x + size, r.y - 4f, 320f, 18f), m.Label, _labelStyle);
            }
        }
        GUI.color = Color.white;
    }

    /// <summary>
    /// Scene view: те же метки gizmo-крестами. OnDrawGizmos вызывается
    /// редактором и продолжает рисовать на паузе — удобно для разбора.
    /// </summary>
    private void OnDrawGizmos()
    {
        if(!_playerCombatService.IsDebug) return;   
        foreach (var m in CombatDebugMarkers.Hits)
            DrawMarkerGizmo(m);
        foreach (var m in CombatDebugMarkers.Persistent.Values)
            DrawMarkerGizmo(m);
        DrawSwingZoneGizmo();
    }

    /// <summary>
    /// Зона rule-based замаха: сфера радиуса атаки (оранжевая) + лучи дуги
    /// в направлении прицела. Видна на паузе — удобно крутить attackRange/hitArcAngle.
    /// </summary>
    private static void DrawSwingZoneGizmo()
    {
        if (!CombatDebugMarkers.SwingActive) return;

        Vector3 c = CombatDebugMarkers.SwingCenter;
        float r = CombatDebugMarkers.SwingRadius;
        float halfArc = CombatDebugMarkers.SwingArcDeg * 0.5f;
        Vector3 dir = CombatDebugMarkers.SwingDir;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
        dir.Normalize();

        Gizmos.color = new Color(1f, 0.55f, 0f, 0.9f);
        Gizmos.DrawWireSphere(c, r);

        const int rays = 9;
        for (int i = 0; i <= rays; i++)
        {
            float t = rays == 0 ? 0f : (float)i / rays;
            float angDeg = Mathf.Lerp(-halfArc, halfArc, t);
            Vector3 d = Quaternion.Euler(0f, angDeg, 0f) * dir;
            Gizmos.DrawLine(c, c + d * r);
        }
        // Центральный луч — направление прицела
        Gizmos.color = new Color(0f, 1f, 1f, 0.9f);
        Gizmos.DrawLine(c, c + dir * r);
    }

    private static void DrawMarkerGizmo(CombatDebugMarkers.Marker m)
    {
        Gizmos.color = m.Color;
        const float r = 0.16f, arm = 0.45f;
        Vector3 p = m.Pos;
        Gizmos.DrawWireSphere(p, r);
        Gizmos.DrawLine(p + Vector3.up * arm, p - Vector3.up * arm);
        Gizmos.DrawLine(p + Vector3.right * arm, p - Vector3.right * arm);
        Gizmos.DrawLine(p + Vector3.forward * arm, p - Vector3.forward * arm);

#if UNITY_EDITOR
        if (!string.IsNullOrEmpty(m.Label))
        {
            Handles.color = m.Color;
            Handles.Label(p + Vector3.up * 0.35f, m.Label);
        }
#endif
    }

    private void EnsureAssets()
    {
        if (_dot == null) _dot = Texture2D.whiteTexture;
        if (_labelStyle == null)
        {
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                normal = { textColor = Color.white }
            };
        }
    }
}
