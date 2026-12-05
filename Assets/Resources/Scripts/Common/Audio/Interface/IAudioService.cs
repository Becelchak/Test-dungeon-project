using System;

/// <summary>
/// Ядро звуковых эффектов: воспроизведение по семантическому ID
/// из AudioDatabase, 2D/3D источники, категории громкости.
/// </summary>
public interface IAudioService
{
    /// <summary>Общая громкость SFX 0..1.</summary>
    float MasterVolume { get; set; }

    /// <summary>Громкость категории 0..1.</summary>
    float GetCategoryVolume(AudioCategory category);
    void SetCategoryVolume(AudioCategory category, float volume);

    /// <summary>2D-звук (UI, уведомления). Играет из AudioListener.</summary>
    void Play(string cueId, float volumeScale = 1f);

    /// <summary>3D-звук в точке мира.</summary>
    void PlayAt(string cueId, UnityEngine.Vector3 position, float volumeScale = 1f);

    /// <summary>3D-звук, привязанный к объекту (следует за ним).</summary>
    void PlayAttached(string cueId, UnityEngine.Transform target, float volumeScale = 1f);

    /// <summary>Остановить все звуки категории.</summary>
    void StopCategory(AudioCategory category);
}
