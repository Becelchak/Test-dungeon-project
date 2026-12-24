using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Боевая стойка оружия: тип урона, набор атак и (опционально) собственная поза
/// оружия в руках. Задаётся в WeaponData.stances — первое стойка является базовой.
/// Переключение — навык CombatStyle (Capability_CombatStyleChange) + действие ChangeCombatStyle.
/// </summary>
[Serializable]
public class WeaponStance
{
    [Tooltip("Отображаемое имя стойки (для UI)")]
    public string stanceName = "Стойка";

    [Header("Damage")]
    [Tooltip("Тип урона в этой стойке")]
    public DamageType damageType = DamageType.True;

    [Header("Attacks")]
    [Tooltip("Атаки, доступные в этой стойке. Если пусто — используется WeaponData.attacks")]
    public List<AttackDefinition> attacks = new List<AttackDefinition>();

    [Header("Weapon Pose")]
    [Tooltip("Использовать позу из этой стойки вместо позы WeaponData")]
    public bool overrideWeaponPose;

    [Tooltip("Смещение модели оружия внутри WeaponHolder в Idle (только если overrideWeaponPose)")]
    public Vector3 weaponHolderOffset;
    [Tooltip("Поворот модели оружия внутри WeaponHolder в Idle, Euler (только если overrideWeaponPose)")]
    public Vector3 weaponHolderRotationOffsetEuler;

    [Tooltip("Смещение модели оружия внутри WeaponHolder на время атаки (только если overrideWeaponPose)")]
    public Vector3 weaponHolderAttackOffset;
    [Tooltip("Поворот модели оружия внутри WeaponHolder на время атаки, Euler (только если overrideWeaponPose)")]
    public Vector3 weaponHolderAttackRotationOffsetEuler;

    [Header("Block Pose")]
    [Tooltip("Своя поза оружия в блоке для этой стойки. Требует overrideWeaponPose + useBlockWeaponPose")]
    public bool useBlockWeaponPose;
    public Vector3 weaponHolderBlockOffset;
    public Vector3 weaponHolderBlockRotationOffsetEuler;
}
