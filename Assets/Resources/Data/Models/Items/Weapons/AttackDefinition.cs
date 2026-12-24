using UnityEngine;

public enum MeleeAttackType
{
    Slash,
    Thrust
}

/// <summary>Режим наведения оси клинка для Slash-атак.</summary>
public enum BladeAimMode
{
    /// <summary>Клинок перпендикулярен радиусу — касательная дуга через цель (горизонтальный взмах).</summary>
    Tangent,
    /// <summary>Клинок направлен в AimPoint напрямую (вертикальный удар/рубка сверху).</summary>
    Direct
}

/// <summary>Куда должна «смотреть» кромка оружия (ось BladeEdge.+X).</summary>
public enum EdgeAimMode
{
    /// <summary>Кромка обращена к точке прицеливания.</summary>
    TowardAim,
    /// <summary>Кромка обращена горизонтально вперёд — к проекции прицела на землю.</summary>
    Forward,
    /// <summary>Кромка обращена вниз (для рубящих ударов сверху).</summary>
    Down,
    /// <summary>Кромка обращена вверх (для нижних подсекающих ударов).</summary>
    Up
}

[CreateAssetMenu(
    fileName = "AttackDefinition",
    menuName = "Game/Combat/AttackDefinition",
    order = 0)]
public class AttackDefinition : ScriptableObject
{
    [Header("Animation")]
    public AnimationClip clip;

    [Header("Type")]
    public MeleeAttackType type = MeleeAttackType.Slash;

    [Header("Thrust — Impact Window (нормализованное время клипа 0..1)")]
    [Range(0f, 1f)]
    [Tooltip("Начало активной фазы удара (где IK включается на полную).")]
    public float thrustImpactStart = 0.2f;

    [Range(0f, 1f)]
    [Tooltip("Конец активной фазы удара (где IK начинает гаснуть).")]
    public float thrustImpactEnd = 0.6f;

    [Range(0.05f, 0.5f)]
    [Tooltip("Длительность плавного включения/выключения IK вокруг окна.")]
    public float thrustWeightRamp = 0.1f;

    [Header("Slash — Body Aim")]
    [Range(0f, 1f)]
    [Tooltip("Насколько сильно корпус наклоняется к цели по высоте (pitch). " +
         "0.9 — заметно, 1 — полностью. Компенсирует промахи по голове.")]
    public float slashBodyAimWeight = 0.9f;

    [Header("Slash — Impact Window (нормализованное время клипа 0..1)")]
    [Range(0f, 1f)]
    [Tooltip("Начало активной фазы удара — здесь оружие доводится к цели.")]
    public float slashImpactStart = 0.35f;

    [Range(0f, 1f)]
    [Tooltip("Конец активной фазы удара.")]
    public float slashImpactEnd = 0.65f;

    [Header("Hit Detection")]
    [Range(10f, 360f)]
    [Tooltip("Угол дуги попадания в градусах. Slash ~100-140, Thrust ~30-60. " +
             "Враги вне дуги урона не получают, даже если в радиусе.")]
    public float hitArcAngle = 120f;

    [Header("Weapon Aim IK")]
    [Range(0f, 1f)]
    [Tooltip("Сила процедурной доводки оружия к AimPoint в окне импакта. " +
             "0 — выключено, 1 — оружие жёстко целится в цель.")]
    public float weaponAimWeight = 0.7f;

    [Range(10f, 180f)]
    [Tooltip("Максимальный угол доводки оружия (градусы). Ограничивает " +
             "выворачивание длинного оружия (древко) при резких углах цели.")]
    public float maxWeaponAimAngle = 60f;

    [Header("Edge Aim")]
    [Range(0f, 1f)]
    [Tooltip("Насколько кромка оружия (BladeEdge.+X на префабе) доводится к цели " +
             "поворотом вокруг оси клинка. 0 — только ось (старое поведение), " +
             "1 — полный контроль кромки. Актуально для Slash-атак топоров и мечей.")]
    public float edgeAimWeight = 0f;

    [Tooltip("Режим оси клинка для Slash: Tangent — касательная дуга (мечи), " +
             "Direct — клинок в точку прицела (рубка сверху, топоры).")]
    public BladeAimMode bladeAimMode = BladeAimMode.Tangent;

    [Tooltip("Направление, куда смотрит кромка: TowardAim — на цель, " +
             "Forward — горизонтально вперёд, Down/Up — по вертикали.")]
    public EdgeAimMode edgeMode = EdgeAimMode.TowardAim;

    /// <summary>Конец окна импакта по типу атаки — после него оружие начинает возврат в Idle.</summary>
    public float ImpactEnd => type == MeleeAttackType.Thrust ? thrustImpactEnd : slashImpactEnd;

    private void OnValidate()
    {
        thrustImpactEnd = Mathf.Max(thrustImpactStart + 0.05f, thrustImpactEnd);
        slashImpactEnd = Mathf.Max(slashImpactStart + 0.05f, slashImpactEnd);
    }
}