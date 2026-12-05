using System;
using UnityEngine;

public interface ITriggerService
{
    void Register(TriggeredEffect trigger);
    void Unregister(TriggeredEffect trigger);

    /// <summary>Полная очистка всех зарегистрированных триггеров (напр. при смене персонажа).</summary>
    void ClearAll();

    void Dispatch(GameEvent evt, GameObject actor);

    void ResetEncounter();
    event Action<TriggeredEffect, GameContext> OnTriggerFired;
}