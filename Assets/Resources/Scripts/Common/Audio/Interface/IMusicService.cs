using System;

/// <summary>
/// Музыкальная подсистема: фоновый саундтрек по локации и состоянию
/// с плавным кроссфейдом. Состояния: Calm / Combat / Boss / LowSanity.
/// </summary>
public interface IMusicService
{
    MusicLocation CurrentLocation { get; }
    MusicState CurrentState { get; }

    /// <summary>Переключить локацию (лагерь/подземелье/диалог/меню).</summary>
    void SetLocation(MusicLocation location);

    /// <summary>Принудительно задать состояние (напр. босс или низкий рассудок).</summary>
    void SetState(MusicState state);

    /// <summary>Снять принудительное состояние — вернуться к авто-логике (Calm/Combat).</summary>
    void ClearForcedState();

    /// <summary>Сигнал боевой активности — продлевает время боевой музыки.</summary>
    void NotifyCombatActivity();

    float MusicVolume { get; set; }
}
