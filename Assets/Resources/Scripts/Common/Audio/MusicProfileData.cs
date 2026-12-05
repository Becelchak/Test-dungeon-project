using System;
using UnityEngine;

/// <summary>
/// Локация, для которой подбирается музыкальный профиль.
/// </summary>
public enum MusicLocation
{
    Camp = 0,
    Dungeon = 1,
    Dialog = 2,
    Menu = 3
}

/// <summary>
/// Состояние музыки внутри локации.
/// Приоритет: Boss > LowSanity > Combat > Calm.
/// </summary>
public enum MusicState
{
    Calm = 0,
    Combat = 1,
    Boss = 2,
    LowSanity = 3
}

/// <summary>
/// Набор музыкальных клипов для одного состояния.
/// </summary>
[Serializable]
public class MusicStateClips
{
    public AudioClip[] clips;
    [Range(0f, 1f)] public float volume = 0.6f;
}

/// <summary>
/// Профиль музыки локации: какие треки играют в каждом состоянии.
/// </summary>
[CreateAssetMenu(fileName = "MusicProfile", menuName = "Audio/Music Profile")]
public class MusicProfileData : ScriptableObject
{
    public MusicLocation location;

    [Header("Клипы по состояниям")]
    public MusicStateClips calm = new MusicStateClips();
    public MusicStateClips combat = new MusicStateClips();
    public MusicStateClips boss = new MusicStateClips();
    public MusicStateClips lowSanity = new MusicStateClips();

    [Header("Переходы")]
    [Tooltip("Скорость кроссфейда между состояниями (vol/sec)")]
    public float fadeSpeed = 0.8f;

    [Tooltip("Сколько секунд без боевых действий держать боевую музыку, прежде чем вернуться в Calm")]
    public float combatHoldTime = 8f;

    public MusicStateClips GetClips(MusicState state)
    {
        switch (state)
        {
            case MusicState.Combat: return combat;
            case MusicState.Boss: return boss;
            case MusicState.LowSanity: return lowSanity;
            default: return calm;
        }
    }
}
