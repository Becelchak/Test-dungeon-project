using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Одна запись звукового эффекта в AudioDatabase.
/// Код обращается к звуку по строковому id, а не по ссылке на клип.
/// </summary>
[Serializable]
public class AudioCueEntry
{
    [Tooltip("Уникальный идентификатор звука, напр. \"weapon_swing\", \"ui_click\"")]
    public string id;

    [Tooltip("Клипы на выбор (случайный при каждом проигрывании)")]
    public AudioClip[] clips;

    public AudioCategory category = AudioCategory.Combat;

    [Range(0f, 1f)]
    public float volume = 1f;

    [Tooltip("Случайный питч в диапазоне [x, y]")]
    public Vector2 pitchRange = new Vector2(0.95f, 1.05f);

    [Tooltip("3D-звук в точке мира (true) или 2D (false)")]
    public bool spatial = true;

    [Tooltip("Максимальная дистанция слышимости для 3D-звука")]
    public float maxDistance = 25f;

    [Tooltip("Минимальный интервал между проигрываниями этого звука (сек). 0 — без ограничений")]
    public float minRetriggerInterval = 0.05f;

    [Tooltip("Зациклить звук (эмбиент, др.)")]
    public bool loop;
}

/// <summary>
/// База звуковых эффектов: семантические ID -> клипы и параметры.
/// </summary>
[CreateAssetMenu(fileName = "AudioDatabase", menuName = "Audio/Audio Database")]
public class AudioDatabase : ScriptableObject
{
    public List<AudioCueEntry> cues = new List<AudioCueEntry>();

    private Dictionary<string, AudioCueEntry> _byId;

    public AudioCueEntry Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (_byId == null)
        {
            _byId = new Dictionary<string, AudioCueEntry>();
            foreach (var cue in cues)
            {
                if (cue == null || string.IsNullOrEmpty(cue.id)) continue;
                if (!_byId.ContainsKey(cue.id))
                    _byId.Add(cue.id, cue);
            }
        }
        return _byId.TryGetValue(id, out var entry) ? entry : null;
    }
}
