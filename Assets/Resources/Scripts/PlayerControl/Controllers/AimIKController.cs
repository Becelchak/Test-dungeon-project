using UnityEngine;
using UnityEngine.Animations.Rigging;

[RequireComponent(typeof(Animator))]
public class AimIKController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private WeaponIKController weaponIK;
    [SerializeField] private CharacterRotator characterRotator;

    [Header("IK Settings")]
    [SerializeField] private float weightLerpSpeed = 8f;

    [Header("Body Aim Smoothing")]
    [Tooltip("Время сглаживания вертикального наклона корпуса (сек). " +
             "AimPoint скачет при смене поверхностей прицела — без сглаживания корпус дёргается.")]
    [SerializeField] private float bodyAimSmoothTime = 0.1f;

    [Header("Debug")]
    [SerializeField] private bool drawDebug = true;

    private Animator _animator;
    private IEquipmentService _equipment;
    private IAimingService _aiming;

    private WeaponData _currentWeapon;
    private AttackDefinition _currentAttack;
    [Tooltip("Вес той или иной атаки и влияния ее на исходную анимацию")]
    private float _currentWeight;
    private float _targetWeight;
    [Tooltip("Прогресс анимации атаки из состояния атаки PlayerAttackState")]
    private float _attackProgress;

    // Сглаженный вертикальный наклон корпуса — сырой pitch из AimPoint
    // скачет при смене поверхностей прицеливания (враг/стена/уровень глаз)
    private float _smoothedPitchDeg;
    private float _pitchSmoothVelocity;

    [Tooltip("Единый объект прицеливания")]
    private Transform _weaponAimTarget;

    public Transform WeaponAimTarget => _weaponAimTarget;

    private void Start()
    {
        _animator = GetComponent<Animator>();
        if (weaponIK == null) weaponIK = GetComponent<WeaponIKController>();
        if (characterRotator == null) characterRotator = GetComponent<CharacterRotator>();

        _equipment = ServiceLocator.Instance.GetService<IEquipmentService>();
        _aiming = ServiceLocator.Instance.GetService<IAimingService>();

        // Найти weaponAimTarget в Rig, если не назначен в редакторе
        var rigBuilder = GetComponentInChildren<RigBuilder>();
        if (rigBuilder != null && rigBuilder.layers != null && rigBuilder.layers.Count > 0)
        {
            var rig = rigBuilder.layers[0].rig;
            if (rig != null)
            {
                _weaponAimTarget = rig.transform.Find("weaponAimTarget");
                if (_weaponAimTarget == null)
                {
                    Debug.LogWarning("[AimIKController] weaponAimTarget не найден в Rig!");
                }
                else
                {
                    Debug.Log("[AimIKController] weaponAimTarget найден и подключен.");
                }
            }
        }

        if (_equipment != null)
        {
            _equipment.OnWeaponChanged += OnWeaponChanged;
            OnWeaponChanged(_equipment.CurrentWeapon);
        }
    }

    private void OnDestroy()
    {
        if (_equipment != null) _equipment.OnWeaponChanged -= OnWeaponChanged;
    }

    private void OnWeaponChanged(WeaponData weapon)
    {
        _currentWeapon = weapon;
        _currentAttack = null;
        if (weapon == null || weapon.weaponPrefab == null) _targetWeight = 0f;
    }

    /// <summary>Включить/выключить слой атаки. Вызывать из PlayerAttackState.</summary>
    public void SetAimActive(bool active)
    {
        if (_currentWeapon == null || _currentWeapon.weaponPrefab == null) return;
        _targetWeight = active ? 1f : 0f;
    }

    /// <summary>Задать активную атаку (Slash/Thrust). null — сброс.</summary>
    public void SetAttackMode(AttackDefinition attack) => _currentAttack = attack;

    /// <summary>Передаётся из PlayerAttackState.Update каждый кадр: _attackTimer / _attackDuration.</summary>
    public void SetAttackProgress(float normalizedProgress)
    {
        _attackProgress = Mathf.Clamp01(normalizedProgress);
    }

    private void LateUpdate()
    {
        _currentWeight = Mathf.MoveTowards(_currentWeight, _targetWeight, weightLerpSpeed * Time.deltaTime);

        // Обновляем позицию weaponAimTarget из AimingService
        if (_weaponAimTarget != null && _aiming != null)
        {
            _weaponAimTarget.position = _aiming.AimPoint;
        }

        UpdateWeaponAim();

        // Отладочные метки: точка прицеливания и кончик оси клинка
        bool aimingNow = _currentAttack != null && _currentWeight > 0.01f
            && weaponIK != null && weaponIK.CurrentPose == WeaponIKController.WeaponPose.Attack;
        if (aimingNow)
        {
            Vector3 aimPos = _weaponAimTarget != null ? _weaponAimTarget.position : _aiming.AimPoint;
            CombatDebugMarkers.SetPersistent("aim", aimPos, Color.cyan, "AIM");

            var wObj = weaponIK.CurrentWeaponObject;
            if (wObj != null && _currentWeapon != null)
            {
                ResolveWeaponAxes(wObj.transform, out Vector3 dbgBlade, out Vector3 dbgEdge);
                CombatDebugMarkers.SetPersistent("blade",
                    wObj.transform.position + wObj.transform.TransformDirection(dbgBlade) * 0.8f,
                    Color.magenta, "BLADE");
                if (dbgEdge.sqrMagnitude > 0.0001f)
                    CombatDebugMarkers.SetPersistent("edge",
                        wObj.transform.position + wObj.transform.TransformDirection(dbgEdge) * 0.8f,
                        Color.blue, "EDGE");
                else
                    CombatDebugMarkers.RemovePersistent("edge");
            }
        }
        else
        {
            CombatDebugMarkers.RemovePersistent("aim");
            CombatDebugMarkers.RemovePersistent("blade");
            CombatDebugMarkers.RemovePersistent("edge");
        }
    }

    /// <summary>
    /// Оси оружия в его локальном пространстве.
    /// Если на префабе есть дочерний «BladeEdge» — ось клинка берётся из
    /// отрезка RightGrip→BladeEdge, ось кромки — из BladeEdge.right (+X).
    /// Иначе fallback: bladeLocalDirection из WeaponData, кромка отсутствует.
    /// </summary>
    private void ResolveWeaponAxes(Transform wt, out Vector3 bladeLocal, out Vector3 edgeLocal)
    {
        bladeLocal = _currentWeapon.bladeLocalDirection;
        if (bladeLocal.sqrMagnitude < 0.0001f) bladeLocal = Vector3.up;
        bladeLocal.Normalize();
        edgeLocal = Vector3.zero;

        Transform edge = wt.Find("BladeEdge");
        if (edge == null) return;

        Transform grip = wt.Find("RightGrip");
        if (grip != null)
        {
            Vector3 g = wt.InverseTransformPoint(grip.position);
            Vector3 e = wt.InverseTransformPoint(edge.position);
            Vector3 axis = e - g;
            if (axis.sqrMagnitude > 0.0001f) bladeLocal = axis.normalized;
        }

        edgeLocal = wt.InverseTransformDirection(edge.right);
        if (edgeLocal.sqrMagnitude > 0.0001f) edgeLocal.Normalize();
        else edgeLocal = Vector3.zero;
    }

    /// <summary>
    /// Процедурная доводка оружия к цели в окне импакта.
    /// Thrust: ось клинка (bladeLocalDirection) целится в AimPoint.
    /// Slash: клинок доводится перпендикулярно радиусу к цели — дуга проходит через AimPoint.
    /// </summary>
    private void UpdateWeaponAim()
    {
        if (_currentAttack == null || _currentWeight < 0.01f) return;
        if (weaponIK == null || weaponIK.CurrentPose != WeaponIKController.WeaponPose.Attack) return;

        var weaponObj = weaponIK.CurrentWeaponObject;
        if (weaponObj == null || _currentWeapon == null) return;

        Transform wt = weaponObj.transform;
        ResolveWeaponAxes(wt, out Vector3 bladeLocal, out Vector3 edgeLocal);

        Vector3 aimPoint = _weaponAimTarget != null ? _weaponAimTarget.position : _aiming.AimPoint;

        Vector3 bladeWorld = wt.TransformDirection(bladeLocal).normalized;
        Vector3 toAim = aimPoint - wt.position;
        if (toAim.sqrMagnitude < 0.04f) return; // слишком близко — не дёргаем оружие

        Vector3 desiredBladeDir;
        Vector3 flatToAim = toAim; flatToAim.y = 0f;
        Vector3 flatToAimDir = flatToAim.sqrMagnitude > 0.01f ? flatToAim.normalized : toAim.normalized;

        if (_currentAttack.type == MeleeAttackType.Thrust)
        {
            desiredBladeDir = toAim.normalized;
        }
        else if (_currentAttack.bladeAimMode == BladeAimMode.Direct)
        {
            // Рубка/удар сверху: ось клинка целится в точку прицела напрямую
            desiredBladeDir = toAim.normalized;
        }
        else
        {
            // Slash Tangent: клинок перпендикулярен радиусу на цель (дуга через AimPoint)
            if (flatToAim.sqrMagnitude < 0.01f) return;
            desiredBladeDir = Vector3.Cross(Vector3.up, flatToAimDir);
            // Выбираем знак, ближайший к текущему клинку, чтобы не было разворота на 180°
            if (Vector3.Dot(bladeWorld, desiredBladeDir) < 0f) desiredBladeDir = -desiredBladeDir;
        }

        float windowW = ComputeWeaponAimWindow(_currentAttack);
        float w = _currentWeight * _currentAttack.weaponAimWeight * windowW;
        if (w < 0.01f) return;

        // Шаг 1: минимальная дуга оси клинка (как раньше)
        Quaternion deltaBlade = Quaternion.FromToRotation(bladeWorld, desiredBladeDir);
        Quaternion delta = deltaBlade;

        // Шаг 2: доводка кромки — roll вокруг оси клинка.
        // Желаемая кромка: направление на цель, спроецированное перпендикулярно оси.
        // edgeAimWeight смешивает roll: 0 — только ось, 1 — кромка точно на цель.
        float edgeWeight = _currentAttack.edgeAimWeight;
        if (edgeWeight > 0.001f && edgeLocal.sqrMagnitude > 0.0001f)
        {
            Vector3 edgeWorld = wt.TransformDirection(edgeLocal).normalized;
            Vector3 edgeAfter = (deltaBlade * edgeWorld).normalized;

            // Желаемое направление кромки по режиму атаки
            Vector3 edgeTarget;
            switch (_currentAttack.edgeMode)
            {
                case EdgeAimMode.Forward: edgeTarget = flatToAimDir; break;
                case EdgeAimMode.Down:    edgeTarget = Vector3.down; break;
                case EdgeAimMode.Up:      edgeTarget = Vector3.up; break;
                default:                  edgeTarget = toAim.normalized; break;
            }

            Vector3 e1 = Vector3.ProjectOnPlane(edgeAfter, desiredBladeDir);
            Vector3 e2 = Vector3.ProjectOnPlane(edgeTarget, desiredBladeDir);
            if (e1.sqrMagnitude > 0.001f && e2.sqrMagnitude > 0.001f)
            {
                e1.Normalize();
                e2.Normalize();
                float roll = Vector3.SignedAngle(e1, e2, desiredBladeDir);
                delta = Quaternion.AngleAxis(roll * edgeWeight, desiredBladeDir) * deltaBlade;
            }
        }

        // Клэмп по углу: длинное оружие не должно выворачиваться целиком
        float aimAngle = Quaternion.Angle(Quaternion.identity, delta);
        float maxAngle = _currentAttack.maxWeaponAimAngle;
        if (aimAngle > maxAngle && aimAngle > 0.01f)
            w *= maxAngle / aimAngle;
        if (w < 0.01f) return;

        // Поворот вокруг СОБСТВЕННОГО origin оружия. Во время атаки
        // оружие спарентено к weaponHolder_R — его origin находится в кисти,
        // поэтому доводка выглядит как поворот в ладони.
        // Раньше пивотом был маркер RightGrip: у оружия с дальним хватом
        // (Poleaxe: RightGrip в ~0.94м от корня) оружие обращалось вокруг
        // точки далеко от руки и визуально «выпадало из ладоней».
        wt.rotation = Quaternion.Slerp(wt.rotation, delta * wt.rotation, w);

        if (drawDebug)
        {
            Debug.DrawRay(wt.position, bladeWorld * 0.8f, Color.magenta);
            Debug.DrawRay(wt.position, desiredBladeDir * 0.8f, Color.cyan);
            Debug.DrawLine(wt.position, aimPoint, Color.white);
        }
    }

    /// <summary>Окно импакта для доводки оружия: Thrust — своё окно, Slash — своё.</summary>
    private float ComputeWeaponAimWindow(AttackDefinition a)
    {
        if (a.type == MeleeAttackType.Thrust)
            return ComputeThrustWeight(a, _attackProgress);

        const float ramp = 0.1f;
        float t = _attackProgress;
        if (t < a.slashImpactStart - ramp) return 0f;
        if (t < a.slashImpactStart)
            return Mathf.SmoothStep(0f, 1f, (t - (a.slashImpactStart - ramp)) / ramp);
        if (t < a.slashImpactEnd) return 1f;
        if (t < a.slashImpactEnd + ramp)
            return Mathf.SmoothStep(1f, 0f, (t - a.slashImpactEnd) / ramp);
        return 0f;
    }

    private void OnAnimatorIK(int layerIndex)
    {
        // IK pass включён на нескольких слоях (Base/Under body/Upper body) —
        // OnAnimatorIK вызывается для каждого, а SetBoneLocalRotation применяет
        // дельту к уже изменённой позе → pitch компаундился бы 3 раза за кадр.
        // Вся IK-логика выполняется один раз — на базовом слое.
        if (layerIndex != 0) return;

        if (_currentWeapon == null || _aiming == null) return;

        var weaponObj = weaponIK != null ? weaponIK.CurrentWeaponObject : null;
        if (weaponObj == null) return;

        bool isAttacking = weaponIK != null
            && weaponIK.CurrentPose == WeaponIKController.WeaponPose.Attack;

        // ─── Правая рука: всегда отключена для AvatarIK ───
        _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
        _animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);

        // ─── Корпус: Slash и Thrust ───
        if (_currentAttack != null && isAttacking)
        {
            if (_currentAttack.type == MeleeAttackType.Slash)
                ApplySlashBodyAim();
            else if (_currentAttack.type == MeleeAttackType.Thrust)
                ApplyThrustBodyAim();
        }
        else
        {
            // Вне атаки сглаженный pitch возвращаем к нулю,
            // чтобы следующий замах не начинался с устаревшего наклона
            _smoothedPitchDeg = Mathf.Lerp(_smoothedPitchDeg, 0f, Time.deltaTime * 10f);
            _pitchSmoothVelocity = 0f;
        }

        // Левая рука двуручного оружия IK'ится Rigging-констрейнтами
        // (TwoBoneIKConstraint в WeaponIKController) — отдельный AvatarIK здесь
        // конфликтовал с ними: оба солвера тянули руку к одной точке
        // с разными поворотами → «сломанные» руки после атаки.
    }

    /// <summary>
    /// Процедурный поворот торса для режущих атак
    /// </summary>
    private void ApplySlashBodyAim()
    {
        ApplyBodyAim(isSlash: true);
    }

    /// <summary>
    /// Процедурный поворот торса для колющих атак
    /// </summary>
    private void ApplyThrustBodyAim()
    {
        ApplyBodyAim(isSlash: false);
    }

    /// <summary>
    /// Общий метод поворота торса для Slash и Thrust
    /// </summary>
    /// <param name="isSlash"></param>
    private void ApplyBodyAim(bool isSlash)
    {
        if (_currentAttack == null) return;

        Vector3 aimPoint = _weaponAimTarget != null ? _weaponAimTarget.position : _aiming.AimPoint;
        Transform chest = _animator.GetBoneTransform(HumanBodyBones.Chest);
        if (chest == null) return;

        Vector3 toAim = aimPoint - chest.position;
        Vector3 flat = toAim; flat.y = 0f;
        float horizontalDist = flat.magnitude;
        if (horizontalDist < 0.3f) return; // слишком близко

        // pitch > 0 → цель выше; pitch < 0 → цель ниже
        float pitchDeg = Mathf.Atan2(toAim.y, horizontalDist) * Mathf.Rad2Deg;
        pitchDeg = Mathf.Clamp(pitchDeg, -50f, 50f);

        // Сглаживание: AimPoint прыгает между поверхностями прицеливания
        // (hitbox врага / стена / заморозка на уровне глаз) — сырой pitch
        // дёргал бы корпус рывками. SmoothDamp держит наклон инерционным.
        _smoothedPitchDeg = Mathf.SmoothDamp(_smoothedPitchDeg, pitchDeg,
            ref _pitchSmoothVelocity, bodyAimSmoothTime);

        // Ось — горизонтальный «right» персонажа (перпендикуляр к model.forward)
        Vector3 modelFwd = characterRotator != null ? characterRotator.rotationModel.forward : transform.forward;
        Vector3 rightAxis = Vector3.Cross(Vector3.up, modelFwd);
        if (rightAxis.sqrMagnitude < 0.001f) rightAxis = transform.right;
        rightAxis.Normalize();

        // Вес: зависит от типа атаки
        float w = _currentWeight * _currentAttack.slashBodyAimWeight;
        if (isSlash)
        {
            // Slash: WindowRamp для ramp in/out
            w *= WindowRamp(_attackProgress, 0.1f, 0.5f); // ramp in 0.1..0.5
            w *= 1f - WindowRamp(_attackProgress, 0.8f, 0.95f); // ramp out 0.8..0.95
        }
        else
        {
            // Thrust: ComputeThrustWeight для окна импакта
            w *= ComputeThrustWeight(_currentAttack, _attackProgress);
        }
        
        if (w < 0.01f) return;

        // Отрисовка для отладки
        if (drawDebug)
        {
            Color lineColor = isSlash ? Color.red : Color.orange;
            Color crossColor = isSlash ? Color.yellow : Color.orange;
            string logPrefix = isSlash ? "SlashBodyAim" : "ThrustBodyAim";
            
            // Линия от груди к AimPoint
            Debug.DrawLine(chest.position, aimPoint, lineColor);
            // Линия от груди по горизонтали
            Vector3 flatAim = chest.position + flat.normalized * horizontalDist;
            Debug.DrawLine(chest.position, flatAim, Color.green);
            // Линия вертикального угла
            Debug.DrawRay(flatAim, Vector3.up * toAim.y, Color.blue);
            // Сам AimPoint
            Debug.DrawRay(aimPoint, Vector3.up * 0.5f, crossColor);
            // Крест на AimPoint для чёткости
            Debug.DrawRay(aimPoint + Vector3.left * 0.3f, Vector3.right * 0.6f, crossColor);
            Debug.DrawRay(aimPoint + Vector3.back * 0.3f, Vector3.forward * 0.6f, crossColor);
            
            Debug.Log($"[{logPrefix}] Pitch: {_smoothedPitchDeg:F2}° (raw {pitchDeg:F2}°), HorizDist: {horizontalDist:F2}m, ToAimY: {toAim.y:F2}m, Weight: {w:F2}, AimPoint: {aimPoint}");
        }

        // Распределить наклон по цепочке костей
        ApplyWorldPitchDelta(HumanBodyBones.Spine, _smoothedPitchDeg * 0.5f, rightAxis, w);
        ApplyWorldPitchDelta(HumanBodyBones.Chest, _smoothedPitchDeg * 0.4f, rightAxis, w);
        ApplyWorldPitchDelta(HumanBodyBones.UpperChest, _smoothedPitchDeg * 0.3f, rightAxis, w);
    }

    /// <summary>Поворот кости вокруг МИРОВОЙ оси на angleDeg, с блендом по weight.</summary>
    private void ApplyWorldPitchDelta(HumanBodyBones bone, float angleDeg, Vector3 worldAxis, float weight)
    {
        if (Mathf.Abs(angleDeg) < 0.05f || weight < 0.01f) return;
        Transform boneT = _animator.GetBoneTransform(bone);
        if (boneT == null || boneT.parent == null) return;

        // Знак: pitch>0 (цель выше) → наклонять корпус НАЗАД (смотреть вверх).
        // AngleAxis(θ, right) при право-рукой системе вращает forward вниз при θ>0,
        Quaternion delta = Quaternion.AngleAxis(-angleDeg, worldAxis);

        Quaternion worldCurrent = boneT.rotation;
        Quaternion worldNew = delta * worldCurrent;
        Quaternion worldBlend = Quaternion.Slerp(worldCurrent, worldNew, weight);

        Quaternion parentWorld = boneT.parent.rotation;
        Quaternion localNew = Quaternion.Inverse(parentWorld) * worldBlend;
        _animator.SetBoneLocalRotation(bone, localNew);
    }

    /// <summary>
    /// Вес IK для Thrust: 0 → ramp in → 1 (impact) → ramp out → 0.
    /// Замах и восстановление полностью отдаются анимации.
    /// </summary>
    private float ComputeThrustWeight(AttackDefinition a, float t)
    {
        float start = a.thrustImpactStart;
        float end = a.thrustImpactEnd;
        float ramp = Mathf.Max(0.02f, a.thrustWeightRamp);

        if (t < start - ramp) return 0f;
        if (t < start)
            return Mathf.SmoothStep(0f, 1f, (t - (start - ramp)) / ramp);
        if (t < end) return 1f;
        if (t < end + ramp)
            return Mathf.SmoothStep(1f, 0f, (t - end) / ramp);
        return 0f;
    }

    /// <summary>Плавное окно: 0 → 1 на [start, start+rampIn], 1 после.</summary>
    private float WindowRamp(float t, float start, float end)
    {
        if (t < start) return 0f;
        if (t < end) return Mathf.SmoothStep(0f, 1f, (t - start) / (end - start));
        return 1f;
    }
}