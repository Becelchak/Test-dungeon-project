using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Реестр отладочных меток боевой системы. Записывается из WeaponDamageSource
/// (попадания) и AimIKController (точка прицеливания / ось клинка).
/// Рисуется CombatDebugOverlay в Game view.
/// </summary>
public static class CombatDebugMarkers
{
    public struct Marker
    {
        public Vector3 Pos;
        public Color Color;
        public string Label;
        public float ExpiresAt; // Time.unscaledTime; <=0 — бессрочная (persistent)
    }

    private static readonly List<Marker> _hits = new List<Marker>(128);
    private static readonly Dictionary<string, Marker> _persistent = new Dictionary<string, Marker>();

    /// <summary>Метка попадания. Не истекает — висит до конца сессии
    /// (FIFO при переполнении), чтобы можно было разобрать на паузе.</summary>
    public static void AddHit(Vector3 pos, Color color, string label)
    {
        _hits.Add(new Marker
        {
            Pos = pos,
            Color = color,
            Label = label,
            ExpiresAt = 0f
        });
        const int maxHits = 100;
        while (_hits.Count > maxHits) _hits.RemoveAt(0);
    }

    /// <summary>Постоянная метка (aim point, blade axis). Перезаписывается каждый кадр.</summary>
    public static void SetPersistent(string key, Vector3 pos, Color color, string label)
    {
        _persistent[key] = new Marker { Pos = pos, Color = color, Label = label, ExpiresAt = 0f };
    }

    /// <summary>Убрать постоянную метку (атака закончилась).</summary>
    public static void RemovePersistent(string key) => _persistent.Remove(key);

    // ---- Зона замаха (rule-based melee) ----
    // Рисуется в Scene view: сфера радиуса атаки + дуга в направлении прицела.
    public static bool SwingActive;
    public static Vector3 SwingCenter;
    public static float SwingRadius;
    public static float SwingArcDeg;
    public static Vector3 SwingDir;

    public static void SetSwingZone(Vector3 center, float radius, float arcDeg, Vector3 dir)
    {
        SwingActive = true;
        SwingCenter = center;
        SwingRadius = radius;
        SwingArcDeg = arcDeg;
        SwingDir = dir;
    }

    public static void ClearSwingZone() => SwingActive = false;

    public static List<Marker> Hits => _hits;
    public static Dictionary<string, Marker> Persistent => _persistent;

    public static void Prune()
    {
        float now = Time.unscaledTime;
        for (int i = _hits.Count - 1; i >= 0; i--)
            if (_hits[i].ExpiresAt > 0f && _hits[i].ExpiresAt < now)
                _hits.RemoveAt(i);
    }
}
