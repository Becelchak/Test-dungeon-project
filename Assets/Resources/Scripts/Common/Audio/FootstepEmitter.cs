using UnityEngine;

/// <summary>
/// Эмиттер звуков шагов для одного передвигающегося объекта
/// (игрок или NPC). Хранит аккумулятор дистанции и по её
/// накоплении проигрывает шаг через IAudioService.
///
/// Накопление инвертировано относительно реальной длины шага:
/// чем выше скорость, тем чаще шаги (короткий strideLength),
/// на медленной походке шаги реже и тише.
///
/// Не MonoBehaviour — создаётся как обычное поле в компоненте
/// движения (PlayerMovementService, NpcController).
/// </summary>
public class FootstepEmitter
{
    [Tooltip("Дистанция между шагами на медленной скорости (м)")]
    public float strideSlow = 2.0f;
    [Tooltip("Дистанция между шагами на максимальной скорости (м)")]
    public float strideFast = 1.1f;
    [Tooltip("Скорость, ниже которой шаги не играются (м/с)")]
    public float minSpeed = 0.4f;
    [Tooltip("Дальность raycast'а определения поверхности (м)")]
    public float rayDistance = 2.5f;

    private float _accumulator;

    /// <summary>
    /// Вызывается каждый FixedUpdate из компонента движения.
    /// </summary>
    /// <param name="position">Позиция объекта (ног)</param>
    /// <param name="speed">Текущая горизонтальная скорость (м/с)</param>
    /// <param name="referenceSpeed">Скорость, считающаяся «быстрой» для нормализации (обычно runSpeed)</param>
    /// <param name="canStep">Внешний гейт: grounded, нужное состояние и т.п.</param>
    /// <param name="root">Корень иерархии — для исключения собственного коллайдера из raycast</param>
    public void Update(Vector3 position, float speed, float referenceSpeed,
        bool canStep, Transform root)
    {
        if (!canStep || speed < minSpeed)
        {
            _accumulator = 0f;
            return;
        }

        _accumulator += speed * Time.fixedDeltaTime;

        float speed01 = referenceSpeed > 0.01f
            ? Mathf.Clamp01(speed / referenceSpeed)
            : 0f;

        // Инверсия: быстрый бег -> короткий stride -> чаще шаги
        float stride = Mathf.Lerp(strideSlow, strideFast, speed01);
        if (_accumulator < stride) return;

        _accumulator = 0f;

        // Определяем поверхность под ногами
        Vector3 origin = position + Vector3.up * 0.5f;
        if (!TryFindGround(origin, root, out Vector3 hitPoint, out SurfaceType surface))
            return;

        string cueId = CueFor(surface);
        float volumeScale = Mathf.Lerp(0.5f, 1f, speed01);

        ServiceLocator.Instance?.GetService<IAudioService>()
            ?.PlayAt(cueId, hitPoint, volumeScale);
    }

    /// <summary>
    /// Raycast вниз: берёт ближайший коллайдер, не принадлежащий самому объекту.
    /// </summary>
    private bool TryFindGround(Vector3 origin, Transform root,
        out Vector3 hitPoint, out SurfaceType surface)
    {
        hitPoint = origin;
        surface = SurfaceType.Generic;

        var hits = Physics.RaycastAll(origin, Vector3.down, rayDistance);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (var hit in hits)
        {
            // Пропускаем коллайдеры самого персонажа
            if (root != null && hit.collider.transform.IsChildOf(root))
                continue;

            hitPoint = hit.point;
            var marker = hit.collider.GetComponentInParent<FootstepSurface>();
            if (marker != null)
                surface = marker.surfaceType;
            return true;
        }
        return false;
    }

    /// <summary>Звук шагов по типу поверхности (id в AudioDatabase).</summary>
    public static string CueFor(SurfaceType type)
    {
        switch (type)
        {
            case SurfaceType.Wood:   return "step_wood";
            case SurfaceType.Stone:  return "step_stone";
            case SurfaceType.Metal:  return "step_metal";
            case SurfaceType.Flesh:  return "step_flesh";
            default:                 return "step_generic";
        }
    }
}
