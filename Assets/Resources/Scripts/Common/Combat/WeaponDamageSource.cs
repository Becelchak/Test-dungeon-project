using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Источник урона оружия. Вешается на коллайдер клинка/дубины/щита.
/// Активируется только в нужные кадры атаки, чтобы не наносить урон постоянно.
/// </summary>
public class WeaponDamageSource : MonoBehaviour
{
    [Tooltip("Активен ли сейчас этот источник урона")]
    public bool IsActive;

    [Tooltip("Базовый урон за попадание")]
    public float BaseDamage;

    [Tooltip("Тип урона")]
    public DamageType DamageType = DamageType.True;

    [Tooltip("Владелец оружия. Если не назначен — ищется автоматически: ближайший IDamageable среди родителей (NpcController для NPC, PlayerDamageReceiver для игрока).")]
    [SerializeField] private Transform _ownerOverride;

    [Tooltip("false — коллайдер не бьёт персонажей (IDamageable), только поверхности уровня. " +
             "Для оружия игрока: урон персонажам наносит rule-based resolver, коллайдер остаётся для стен/механизмов.")]
    public bool affectsCharacters = true;

    private Transform _owner;
    private bool _ownerResolved;
    private HashSet<IDamageable> _hitTargets = new HashSet<IDamageable>();
    private HashSet<HittableSurface> _hitSurfaces = new HashSet<HittableSurface>();

    /// <summary>
    /// Определяет владельца оружия: явный override, иначе ближайший IDamageable
    /// среди родителей, иначе корень иерархии (старое поведение).
    /// </summary>
    private Transform ResolveOwner()
    {
        if (_ownerOverride != null) return _ownerOverride;
        if (!_ownerResolved)
        {
            var damageable = GetComponentInParent<IDamageable>();
            _owner = damageable != null ? damageable.Transform : null;
            _ownerResolved = true;
        }
        return _owner;
    }

    private void Awake()
    {
        // Для срабатывания OnTriggerEnter хотя бы на одном из объектов должен быть Rigidbody
        var rb = GetComponent<Rigidbody>();
        if (rb == null)
        {
            rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        var collider = GetComponent<Collider>();
        if (collider != null && !collider.isTrigger)
        {
            Debug.LogWarning($"[WeaponDamageSource] Коллайдер на {gameObject.name} не является триггером. Урон не будет регистрироваться. Включи IsTrigger.");
        }
    }

    /// <summary>
    /// Сбрасывает список уже поражённых целей. Вызывается при начале новой атаки.
    /// </summary>
    public void ResetHits()
    {
        _hitTargets.Clear();
        _hitSurfaces.Clear();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsActive) return;

        // Проверка попадания в щит
        var shieldMarker = other.GetComponent<ShieldMarker>();
        if (shieldMarker != null)
        {
            // Проверка блокирует ли владелец щита или просто носит его
            if (IsShieldOwnerBlocking(shieldMarker.Owner))
            {
                Debug.Log($"[WeaponDamageSource] Атака заблокирована щитом {other.gameObject.name}");
            }
        }

        var target = affectsCharacters ? other.GetComponentInParent<IDamageable>() : null;
        if (target == null)
        {
            // Не damageable — проверяется ударяемая поверхность
            // (стены, двери, ящики, механизмы уровня)
            var surface = other.GetComponentInParent<HittableSurface>();
            if (surface != null && _hitSurfaces.Add(surface))
            {
                Vector3 surfacePoint = other.ClosestPoint(transform.position);
                // Один взмах — один звук на объект поверхности,
                // даже если клинок задел несколько её коллайдеров
                ServiceLocator.Instance?.GetService<IAudioService>()
                    ?.PlayAt(surface.ResolveCueId(), surfacePoint);
                CombatDebugMarkers.AddHit(surfacePoint, new Color(0.6f, 0.6f, 0.6f),
                    $"SURFACE {surface.name}");
            }
            return;
        }

        Transform owner = ResolveOwner();

        // Не бьём самих себя
        if (owner != null)
        {
            if (target.Transform == owner
                || target.Transform.IsChildOf(owner)
                || owner.IsChildOf(target.Transform)) return;
        }
        else if (target.Transform.root == transform.root) return;

        // Один взмах — одно попадание в цель
        if (_hitTargets.Contains(target)) return;

        var hitbox = other.GetComponent<NpcHitbox>();
        float multiplier = hitbox != null ? hitbox.DamageMultiplier : 1f;
        if(hitbox != null)
            Debug.Log($"Удар пришелся по {hitbox.HitboxType} {target.Transform.name}!");

        // Piercer: без Capability_MultyTargetDamage каждый доп. враг в одном взмахе
        // снижает урон на MultiTargetFalloffPerExtra (умножается за каждую цель сверх первой)
        int hitIndex = _hitTargets.Count + 1;
        multiplier *= GetMultiTargetFalloff(hitIndex);

        var info = new DamageInfo
        {
            BaseDamage = BaseDamage,
            DamageMultiplier = multiplier,
            DamageType = DamageType,
            Attacker = owner != null ? owner : transform.root,
            HitboxType = hitbox != null ? hitbox.HitboxType : HitboxType.Other,
            HitPoint = other.ClosestPoint(transform.position),
            WasBlocked = shieldMarker != null && IsShieldOwnerBlocking(shieldMarker.Owner),
            ShieldHit = shieldMarker != null ? other.gameObject : null
        };

        target.ApplyDamage(info);
        _hitTargets.Add(target);

        CombatDebugMarkers.AddHit(info.HitPoint, Color.red,
            $"HIT {info.BaseDamage * info.DamageMultiplier:F0} {info.DamageType} {info.HitboxType} → {target.Transform.name}");

        // Звук попадания в точке контакта
        ServiceLocator.Instance?.GetService<IAudioService>()
            ?.PlayAt("combat_hit", info.HitPoint);
    }

    private float GetMultiTargetFalloff(int hitIndex)
    {
        if (hitIndex <= 1) return 1f;

        // Штраф действует только для оружия игрока
        Transform owner = ResolveOwner();
        if (owner == null || owner.GetComponentInParent<PlayerDamageReceiver>() == null) return 1f;

        var stats = ServiceLocator.Instance?.GetService<ICharacterStatsCalculator>()?.CurrentStats;
        if (stats == null) return 1f;

        // Навык Piercer снимает штраф полностью
        if (stats.HasCapability(ModifierTarget.Capability_MultyTargetDamage)) return 1f;

        // Величина штрафа — стат MultiTargetDamageFalloff (база 0.8 = -20% за цель),
        // модифицируется навыками и снаряжением
        float falloff = Mathf.Clamp(stats.MultiTargetDamageFalloff, 0f, 1f);
        return Mathf.Pow(falloff, hitIndex - 1);
    }

    /// <summary>
    /// Scene view: габариты коллайдера источника урона.
    /// Жёлтый — активен (урон сейчас наносится), серый — неактивен.
    /// </summary>
    private void OnDrawGizmos()
    {
        Gizmos.color = IsActive ? new Color(1f, 0.85f, 0.1f, 0.9f) : new Color(0.5f, 0.5f, 0.5f, 0.35f);
        var col = GetComponent<Collider>();
        if (col == null) return;

        if (col is BoxCollider box)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.center, box.size);
            Gizmos.matrix = Matrix4x4.identity;
        }
        else if (col is SphereCollider sphere)
        {
            Gizmos.DrawWireSphere(transform.TransformPoint(sphere.center), sphere.radius);
        }
        else if (col is CapsuleCollider capsule)
        {
            Vector3 c = transform.TransformPoint(capsule.center);
            Vector3 dir = capsule.direction == 0 ? transform.right
                       : capsule.direction == 1 ? transform.up
                       : transform.forward;
            float half = Mathf.Max(0f, capsule.height * 0.5f - capsule.radius);
            Gizmos.DrawWireSphere(c + dir * half, capsule.radius);
            Gizmos.DrawWireSphere(c - dir * half, capsule.radius);
            Gizmos.DrawLine(c + dir * half, c - dir * half);
        }
        else
        {
            Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
        }
    }

    /// <summary>
    /// Проверяет, блокирует ли владелец щита в данный момент.
    /// </summary>
    private bool IsShieldOwnerBlocking(Transform shieldOwner)
    {
        if (shieldOwner == null) return false;

        // Ищем боевой сервис игрока
        var combatService = shieldOwner.GetComponent<IPlayerCombatService>();
        if (combatService == null)
        {
            // Пробуем найти через ServiceLocator
            combatService = ServiceLocator.Instance?.GetService<IPlayerCombatService>();
        }

        return combatService != null && combatService.IsBlocking;
    }
}
