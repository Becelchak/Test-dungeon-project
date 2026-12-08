using EventBusSystem;
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Музыкальный движок: два AudioSource для кроссфейда, выбор трека
/// по локации (MusicDatabase) и состоянию (Calm/Combat/Boss/LowSanity).
///
/// Авто-логика:
///  - Combat включается по NotifyCombatActivity() и держится combatHoldTime
///    секунд после последней активности;
///  - Boss/LowSanity — только через SetState() (внешние системы решают,
///    когда активировать); ClearForcedState() возвращает авто-режим.
/// Локация определяется по имени сцены через sceneNameKeywords.
/// </summary>
public class MusicService : BaseService, IMusicService,
    IEnemyKilledEventSubscriber,
    INpcCombatStateChangedSubscriber
{
    [Header("Данные")]
    [SerializeField] private MusicDatabase database;

    [Header("Маппинг сцен")]
    [Tooltip("Подстрока имени сцены -> локация. Проверяются по порядку.")]
    [SerializeField] private SceneLocationRule[] sceneLocationRules = new SceneLocationRule[0];

    [Header("Настройки")]
    [SerializeField] private float fadeSpeed = 1.2f;
    [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.55f;

    private AudioSource _sourceA;
    private AudioSource _sourceB;
    private AudioSource _active;
    private AudioSource _fading;

    private MusicLocation _location = MusicLocation.Camp;
    private MusicProfileData _profile;
    private MusicState _state = MusicState.Calm;
    private MusicState? _forcedState;
    private float _combatUntil = -1f;

    /// <summary>NPC, находящиеся сейчас в боевом состоянии. Боевая музыка играет,
    /// пока сет непуст (плюс гистерезис combatHoldTime после выхода последнего).</summary>
    private readonly HashSet<NpcStateMachine> _combatNpcs = new HashSet<NpcStateMachine>();

    private IInputService _inputService;

    public MusicLocation CurrentLocation => _location;
    public MusicState CurrentState => _state;
    public float MusicVolume { get => musicVolume; set => musicVolume = Mathf.Clamp01(value); }

    protected override Type GetServiceType() => typeof(IMusicService);

    private void Awake()
    {
        base.Awake();
        _sourceA = CreateSource("Music_A");
        _sourceB = CreateSource("Music_B");
        _active = _sourceA;
    }

    private AudioSource CreateSource(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 0f;
        return source;
    }

    private void Start()
    {
        EventBus.Subscribe(this);
        _inputService = ServiceLocator.Instance.GetService<IInputService>();
        if (_inputService != null)
            _inputService.OnAttack += HandleAttack;
        DetectLocationFromActiveScene();
    }

    private void OnDestroy()
    {
        if (_inputService != null)
            _inputService.OnAttack -= HandleAttack;
        EventBus.Unsubscribe(this);
        base.OnDestroy();
    }

    private void Update()
    {
        UpdateFades();
        UpdateAutoState();
    }

    public void SetLocation(MusicLocation location)
    {
        if (_location == location) return;
        _location = location;
        _profile = database != null ? database.Get(location) : null;
        Debug.Log($"[MusicService] Локация: {location}, профиль: {(_profile != null ? _profile.name : "отсутствует")}");
        PlayCurrentState();
    }

    public void SetState(MusicState state)
    {
        _forcedState = state;
        ApplyState(state);
    }

    public void ClearForcedState()
    {
        _forcedState = null;
        UpdateAutoState();
    }

    public void NotifyCombatActivity()
    {
        float hold = _profile != null ? _profile.combatHoldTime : 8f;
        _combatUntil = Time.unscaledTime + hold;
        UpdateAutoState();
    }

    private void UpdateAutoState()
    {
        if (_forcedState.HasValue) return;

        PurgeDeadCombatNpcs();

        bool anyCombat = _combatNpcs.Count > 0;
        bool inHoldWindow = _combatUntil > 0f && Time.unscaledTime < _combatUntil;
        if (anyCombat || inHoldWindow)
            ApplyState(MusicState.Combat);
        else
            ApplyState(MusicState.Calm);
    }

    /// <summary>Лениво вычищает из сета уничтоженных/погибших NPC
    /// (на случай если OnDestroy не успел или не сработал).</summary>
    private void PurgeDeadCombatNpcs()
    {
        if (_combatNpcs.Count == 0) return;
        _combatNpcs.RemoveWhere(npc =>
            npc == null ||
            npc.Controller == null ||
            !npc.Controller.IsAlive);
    }

    private void ApplyState(MusicState state)
    {
        if (_state == state && _active != null && _active.isPlaying) return;
        _state = state;
        PlayCurrentState();
    }

    private void PlayCurrentState()
    {
        if (_profile == null) return;

        var clips = _profile.GetClips(_state);

        // Фолбэк: если для состояния нет клипов — играем calm-трек
        if ((clips == null || clips.clips == null || clips.clips.Length == 0) && _state != MusicState.Calm)
            clips = _profile.calm;

        if (clips == null || clips.clips == null || clips.clips.Length == 0)
        {
            // Нет клипов вообще — глушим текущий трек
            if (_active != null) _active.Stop();
            return;
        }

        var clip = clips.clips[UnityEngine.Random.Range(0, clips.clips.Length)];
        if (clip == null) return;

        // Кроссфейд: текущий активный гасим, новый запускаем
        if (_active != null && _active.isPlaying)
        {
            _fading = _active;
            _active = (_active == _sourceA) ? _sourceB : _sourceA;
        }
        else
        {
            _active = (_active == _sourceA || !_sourceA.isPlaying) ? _sourceA : _sourceB;
            _fading = null;
        }

        _active.clip = clip;
        _active.volume = 0f;
        _active.Play();
        _activeTargetVolume = clips.volume * musicVolume;

        Debug.Log($"[MusicService] Трек: {_state} @ {_location} -> {clip.name}");
    }

    private float _activeTargetVolume;

    private void UpdateFades()
    {
        float speed = (_profile != null ? _profile.fadeSpeed : fadeSpeed) * Time.unscaledDeltaTime;

        if (_active != null && _active.isPlaying)
            _active.volume = Mathf.MoveTowards(_active.volume, _activeTargetVolume, speed);

        if (_fading != null)
        {
            _fading.volume = Mathf.MoveTowards(_fading.volume, 0f, speed);
            if (_fading.volume <= 0.001f)
            {
                _fading.Stop();
                _fading = null;
            }
        }
    }

    private void DetectLocationFromActiveScene()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var rule in sceneLocationRules)
        {
            if (!string.IsNullOrEmpty(rule.sceneNameContains)
                && scene.name.IndexOf(rule.sceneNameContains, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SetLocation(rule.location);
                return;
            }
        }
        SetLocation(MusicLocation.Camp);
    }

    /// <summary>Вызывается при каждой загруженной сцене (см. OnSceneLoaded ниже).</summary>
    private void OnEnable() => UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable() => UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;

    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        DetectLocationFromActiveScene();
    }

    // Боевая активность: атака игрока — дополнительный сигнал (продлевает боевой трек).
    // Основной источник истины — боевые состояния NPC (OnNpcCombatStateChanged).
    private void HandleAttack()
    {
        if (_state == MusicState.Combat)
            UpdateAutoState();
    }

    public void OnEnemyKilled(EnemyKilledEvent evt)
    {
        if (evt.Killer != null && evt.Killer.CompareTag("Player"))
            NotifyCombatActivity();
    }

    public void OnNpcCombatStateChanged(NpcCombatStateChangedEvent evt)
    {
        if (evt == null || evt.Npc == null) return;

        if (evt.InCombat)
            _combatNpcs.Add(evt.Npc);
        else
            _combatNpcs.Remove(evt.Npc);

        // Последний NPC вышел из боя — гистерезис: боевой трек ещё combatHoldTime
        // доигрывает, прежде чем вернуться в Calm.
        if (_combatNpcs.Count == 0)
        {
            float hold = _profile != null ? _profile.combatHoldTime : 8f;
            _combatUntil = Time.unscaledTime + hold;
        }

        UpdateAutoState();
    }
}

/// <summary>
/// Правило маппинга: подстрока имени сцены -> музыкальная локация.
/// </summary>
[Serializable]
public class SceneLocationRule
{
    public string sceneNameContains;
    public MusicLocation location;
}
