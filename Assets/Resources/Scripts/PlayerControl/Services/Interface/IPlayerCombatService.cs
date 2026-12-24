﻿using UnityEngine;

/// <summary>
/// Сервис, отвечающий за бой игрока: получение урона, блок, идеальный блок/парирование.
/// </summary>
public interface IPlayerCombatService
{
    /// <summary>Возвращает true, если игрок сейчас удерживает блок.</summary>
    bool IsBlocking { get; }

    /// <summary>Время (Time.time), когда блок был активирован последний раз.</summary>
    float BlockStartTime { get; }

    /// <summary>Возвращает true, если сейчас активно окно парирования.</summary>
    bool IsParrying { get; }

    /// <summary>Время (Time.time), когда парирование было активировано.</summary>
    float ParryStartTime { get; }

    /// <summary>Текущее окно парирования в секундах.</summary>
    float ParryWindow { get; }
    /// <summary>
    /// Определяет отрисовку дебага меток боевой системы
    /// </summary>
    bool IsDebug { get; }

    /// <summary>Устанавливает состояние блока. Вызывается из PlayerStateMachine при нажатии/отпускании кнопки блока.</summary>
    void SetBlocking(bool isBlocking);

    /// <summary>
    /// Пытается начать парирование. Снимает стамину и открывает окно парирования.
    /// </summary>
    bool TryStartParry();

    /// <summary>
    /// Наносит урон игроку с учётом активного блока/парирования.
    /// </summary>
    /// <param name="damageInfo">Информация об атаке (включая WasBlocked для направленного блока).</param>
    void ApplyDamage(DamageInfo damageInfo);

    /// <summary>
    /// Отвечает за включение/выключение триггера у текущего оружия игрока
    /// </summary>
    /// <param name="isAttack"></param>
    /// <param name="isWeakAttack">Является ли атака ослабленной (нехватка стамины).</param>
    void SetWeaponDamageSource(bool isAttack, bool isWeakAttack = false);

    /// <summary>
    /// Возвращает true, если игрок мёртв.
    /// </summary>
    bool IsDead { get; }

    /// <summary>
    /// Режим неуязвимости (для отладки).
    /// </summary>
    bool IsGodMode { get; set; }

    /// <summary>
    /// Пытается начать атаку. Расходует стамину и возвращает флаг слабой атаки.
    /// </summary>
    bool TryStartAttack(out bool isWeakAttack);

    /// <summary>
    /// Начало melee-замаха: считает урон и параметры зоны попадания (радиус/дуга).
    /// Урон персонажам наносится через UpdateMeleeSwing в окне импакта.
    /// </summary>
    void BeginMeleeSwing(AttackDefinition attack, WeaponData weapon, bool isWeakAttack);

    /// <summary>Тикает в окне импакта с нормализованным прогрессом клипа (0..1).</summary>
    void UpdateMeleeSwing(float normalizedProgress);

    /// <summary>Конец замаха: сброс hit-сета и коллайдера оружия.</summary>
    void EndMeleeSwing();

    /// <summary>
    /// Воскрешает игрока (для консоли разработчика/респауна).
    /// </summary>
    void Revive();

    void SetGodMode(bool isGodMode);
}
