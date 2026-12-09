using UnityEngine;

/// <summary>
/// Помечает объект как «ударяемую поверхность»: оружие при попадании
/// проиграет звук материала даже если у объекта нет IDamageable
/// Вешается на родителя составного объекта — ищется через GetComponentInParent.
/// </summary>
public class HittableSurface : MonoBehaviour
{
    [Tooltip("Материал поверхности — определяет звук по умолчанию")]
    public SurfaceType surfaceType = SurfaceType.Generic;

    [Tooltip("Явный cue-id из AudioDatabase. Если задан — перекрывает звук по типу поверхности")]
    public string impactCueIdOverride;

    /// <summary>Разрешает cue-id для поверхности: override или маппинг по типу.</summary>
    public string ResolveCueId()
    {
        if (!string.IsNullOrEmpty(impactCueIdOverride))
            return impactCueIdOverride;
        return DefaultCueFor(surfaceType);
    }

    /// <summary>Звук попадания по типу поверхности (id в AudioDatabase).</summary>
    public static string DefaultCueFor(SurfaceType type)
    {
        switch (type)
        {
            case SurfaceType.Wood:   return "hit_wood";
            case SurfaceType.Stone:  return "hit_stone";
            case SurfaceType.Metal:  return "hit_metal";
            case SurfaceType.Flesh:  return "combat_hit"; // тот же звук, что урон по плоти
            default:                 return "hit_generic";
        }
    }
}
