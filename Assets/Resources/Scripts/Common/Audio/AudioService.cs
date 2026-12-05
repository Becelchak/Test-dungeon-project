using EventBusSystem;
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// РџСѓР» Р·РІСѓРєРѕРІС‹С… РёСЃС‚РѕС‡РЅРёРєРѕРІ. 2D-РёСЃС‚РѕС‡РЅРёРєРё вЂ” РґРµС‚Рё СЃРµСЂРІРёСЃР° (UI/Р°РјР±РёРµРЅС‚),
/// 3D-РёСЃС‚РѕС‡РЅРёРєРё вЂ” РѕС‚РґРµР»СЊРЅС‹Р№ РїСѓР», РїРѕР·РёС†РёРѕРЅРёСЂСѓРµРјС‹Р№ РІ РјРёСЂРµ.
/// РџРѕРґРїРёСЃС‹РІР°РµС‚СЃСЏ РЅР° РєР»СЋС‡РµРІС‹Рµ СЃРѕР±С‹С‚РёСЏ РёРіСЂС‹ Рё РїСЂРѕРёРіСЂС‹РІР°РµС‚
/// СЃРµРјР°РЅС‚РёС‡РµСЃРєРёРµ Р·РІСѓРєРё РёР· AudioDatabase.
/// </summary>
public class AudioService : BaseService, IAudioService,
    IItemPickedUpEventSubscriber,
    INotificationAddedEventSubscriber,
    IParryEventSubscriber,
    IPerfectBlockEventSubscriber,
    IPlayerDiedEventSubscriber
{
    [Header("Р”Р°РЅРЅС‹Рµ")]
    [SerializeField] private AudioDatabase database;

    [Header("РџСѓР»")]
    [SerializeField] private int uiPoolSize = 6;
    [SerializeField] private int worldPoolSize = 16;

    private const float UiMaxDistance = 500f;

    private readonly List<AudioSource> _uiSources = new List<AudioSource>();
    private readonly List<AudioSource> _worldSources = new List<AudioSource>();
    private readonly Dictionary<string, float> _lastPlayTime = new Dictionary<string, float>();
    private readonly float[] _categoryVolumes = new float[6];

    private IInputService _inputService;

    public float MasterVolume { get; set; } = 1f;

    protected override Type GetServiceType() => typeof(IAudioService);

    private void Awake()
    {
        base.Awake();

        for (int i = 0; i < 6; i++) _categoryVolumes[i] = 1f;

        for (int i = 0; i < uiPoolSize; i++)
            _uiSources.Add(CreateSource("UI_" + i, spatial: false));

        for (int i = 0; i < worldPoolSize; i++)
            _worldSources.Add(CreateSource("World_" + i, spatial: true));
    }

    private void Start()
    {
        _inputService = ServiceLocator.Instance.GetService<IInputService>();
        if (_inputService != null)
            _inputService.OnAttack += HandleAttack;

        EventBus.Subscribe(this);
    }

    private void OnDestroy()
    {
        if (_inputService != null)
            _inputService.OnAttack -= HandleAttack;

        EventBus.Unsubscribe(this);
        base.OnDestroy();
    }

    private AudioSource CreateSource(string name, bool spatial)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = spatial ? 1f : 0f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 2f;
        source.dopplerLevel = 0f;
        return source;
    }

    public float GetCategoryVolume(AudioCategory category)
    {
        int idx = (int)category;
        return idx >= 0 && idx < _categoryVolumes.Length ? _categoryVolumes[idx] : 1f;
    }

    public void SetCategoryVolume(AudioCategory category, float volume)
    {
        int idx = (int)category;
        if (idx >= 0 && idx < _categoryVolumes.Length)
            _categoryVolumes[idx] = Mathf.Clamp01(volume);
    }

    public void Play(string cueId, float volumeScale = 1f)
    {
        var cue = database != null ? database.Get(cueId) : null;
        if (!ValidateCue(cueId, cue)) return;

        PlayOnSource(SelectSource(_uiSources), cue, volumeScale, force2D: true);
    }

    public void PlayAt(string cueId, Vector3 position, float volumeScale = 1f)
    {
        var cue = database != null ? database.Get(cueId) : null;
        if (!ValidateCue(cueId, cue)) return;

        var source = SelectSource(_worldSources);
        source.transform.position = position;
        PlayOnSource(source, cue, volumeScale);
    }

    public void PlayAttached(string cueId, Transform target, float volumeScale = 1f)
    {
        var cue = database != null ? database.Get(cueId) : null;
        if (!ValidateCue(cueId, cue)) return;

        var source = SelectSource(_worldSources);
        if (target != null)
        {
            source.transform.SetParent(target, false);
            source.transform.localPosition = Vector3.zero;
        }
        PlayOnSource(source, cue, volumeScale);

        // Р’РѕР·РІСЂР°С‰Р°РµРј РІ РїСѓР» РїРѕСЃР»Рµ Р·Р°РІРµСЂС€РµРЅРёСЏ, С‡С‚РѕР±С‹ РЅРµ РЅР°РєР°РїР»РёРІР°С‚СЊ РґРµС‚РµР№ РЅР° С†РµР»СЏС…
        if (target != null)
            StartCoroutine(DetachAfterPlay(source, target));
    }

    private System.Collections.IEnumerator DetachAfterPlay(AudioSource source, Transform oldParent)
    {
        // Р–РґС‘Рј РєРѕРЅС†Р° РІРѕСЃРїСЂРѕРёР·РІРµРґРµРЅРёСЏ (СЃ Р·Р°РїР°СЃРѕРј РЅР° СЃР»СѓС‡Р°Р№ РїРѕРІС‚РѕСЂРЅРѕРіРѕ РёСЃРїРѕР»СЊР·РѕРІР°РЅРёСЏ РёСЃС‚РѕС‡РЅРёРєР°)
        float timeout = Time.unscaledTime + 30f;
        while (source != null && source.isPlaying && Time.unscaledTime < timeout)
            yield return null;

        if (source != null && oldParent != null && source.transform.parent == oldParent)
        {
            source.transform.SetParent(transform, false);
            source.transform.localPosition = Vector3.zero;
        }
    }

    public void StopCategory(AudioCategory category)
    {
        foreach (var s in _uiSources)
            if (s != null && CategoryOf(s) == ((int)category) && s.isPlaying) s.Stop();
        foreach (var s in _worldSources)
            if (s != null && CategoryOf(s) == ((int)category) && s.isPlaying) s.Stop();
    }

    private int CategoryOf(AudioSource source)
    {
        var idx = source.GetComponent<AudioSourceCategoryTag>();
        return idx != null ? idx.Category : -1;
    }

    private bool ValidateCue(string cueId, AudioCueEntry cue)
    {
        if (cue == null)
        {
            Debug.LogWarning($"[AudioService] Р—РІСѓРє '{cueId}' РЅРµ РЅР°Р№РґРµРЅ РІ AudioDatabase");
            return false;
        }
        if (cue.clips == null || cue.clips.Length == 0 || cue.clips[0] == null)
        {
            Debug.LogWarning($"[AudioService] РЈ Р·РІСѓРєР° '{cueId}' РЅРµС‚ РЅР°Р·РЅР°С‡РµРЅРЅС‹С… РєР»РёРїРѕРІ");
            return false;
        }

        // РўСЂРѕС‚С‚Р»РёРЅРі РїРѕ РјРёРЅРёРјР°Р»СЊРЅРѕРјСѓ РёРЅС‚РµСЂРІР°Р»Сѓ
        if (cue.minRetriggerInterval > 0f)
        {
            float now = Time.unscaledTime;
            if (_lastPlayTime.TryGetValue(cueId, out float last) && now - last < cue.minRetriggerInterval)
                return false;
            _lastPlayTime[cueId] = now;
        }
        return true;
    }

    private void PlayOnSource(AudioSource source, AudioCueEntry cue, float volumeScale, bool force2D = false)
    {
        if (source == null || cue.clips.Length == 0) return;

        var clip = cue.clips[UnityEngine.Random.Range(0, cue.clips.Length)];
        if (clip == null) return;

        bool spatial = cue.spatial && !force2D;
        source.clip = clip;
        source.volume = Mathf.Clamp01(MasterVolume * GetCategoryVolume(cue.category) * cue.volume * volumeScale);
        source.pitch = UnityEngine.Random.Range(cue.pitchRange.x, cue.pitchRange.y);
        source.maxDistance = spatial ? cue.maxDistance : UiMaxDistance;
        source.spatialBlend = spatial ? 1f : 0f;
        source.loop = cue.loop;

        // РўРµРі РєР°С‚РµРіРѕСЂРёРё РґР»СЏ StopCategory
        var tag = source.GetComponent<AudioSourceCategoryTag>();
        if (tag == null) tag = source.gameObject.AddComponent<AudioSourceCategoryTag>();
        tag.Category = (int)cue.category;

        source.Play();
    }

    private AudioSource SelectSource(List<AudioSource> pool)
    {
        // РЎРІРѕР±РѕРґРЅС‹Р№ РёСЃС‚РѕС‡РЅРёРє
        foreach (var s in pool)
            if (s != null && !s.isPlaying) return s;

        // Р’СЃРµ Р·Р°РЅСЏС‚С‹ вЂ” РіР»СѓС€РёРј СЃР°РјС‹Р№ СЃС‚Р°СЂС‹Р№ РїРѕ time
        AudioSource oldest = null;
        foreach (var s in pool)
        {
            if (s == null) continue;
            if (oldest == null || s.time > oldest.time) oldest = s;
        }
        return oldest;
    }

    // ===== РЎРѕР±С‹С‚РёСЏ РёРіСЂС‹ -> Р·РІСѓРєРё =====

    private void HandleAttack()
    {
        Play("weapon_swing");
    }

    public void OnItemPickedUp(ItemPickedUpEvent evt) => Play("item_pickup");

    public void OnNotificationAdded(NotificationAddedEvent evt) => Play("ui_notification");

    public void OnParryEvent(ParrySuccessEvent evt) => Play("parry_success");

    public void OnPerfectBlock(PerfectBlockEvent evt) => Play("perfect_block");

    public void OnPlayerDied(PlayerDiedEvent evt) => Play("player_death");
}

/// <summary>
/// Р’РЅСѓС‚СЂРµРЅРЅРёР№ С‚РµРі РєР°С‚РµРіРѕСЂРёРё РЅР° AudioSource (РґР»СЏ StopCategory).
/// </summary>
internal class AudioSourceCategoryTag : MonoBehaviour
{
    public int Category;
}
