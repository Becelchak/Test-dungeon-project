using UnityEngine;

/// <summary>
/// Тип поверхности для звука попадания оружия.
/// Используется компонентом HittableSurface для выбора cue в AudioDatabase.
/// </summary>
public enum SurfaceType
{
    [Tooltip("Универсальная/неопределённая поверхность")]
    Generic,
    [Tooltip("Дерево: ящики, двери, мебель")]
    Wood,
    [Tooltip("Камень/бетон: стены, колонны, пол")]
    Stone,
    [Tooltip("Металл: доспехи-не-цели, механизмы, цепи")]
    Metal,
    [Tooltip("Плоть: мишени, чучела (для не-IDamageable объектов)")]
    Flesh
}
