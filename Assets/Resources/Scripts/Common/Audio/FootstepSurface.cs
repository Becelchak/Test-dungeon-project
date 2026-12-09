using UnityEngine;

/// <summary>
/// Маркер пола для звуков шагов. Вешается на поверхности,
/// по которым может ходить персонаж (полы, платформы, дороги).
/// Носитель шага делает raycast вниз и ищет этот компонент
/// через GetComponentInParent на попавшем коллайдере.
/// </summary>
public class FootstepSurface : MonoBehaviour
{
    [Tooltip("Материал поверхности — определяет набор звуков шагов")]
    public SurfaceType surfaceType = SurfaceType.Generic;
}
