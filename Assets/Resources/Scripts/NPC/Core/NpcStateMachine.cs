﻿using EventBusSystem;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// State Machine NPC. Хранит ссылки на все сервисы и управляет текущим состоянием.
/// </summary>
public class NpcStateMachine : MonoBehaviour, IParryEventSubscriber
{
    public NpcController Controller { get; private set; }
    public Animator Animator { get; private set; }
    public NpcAnimationController AnimationController { get; private set; }
    public NpcCombatService Combat { get; private set; }
    public NpcPerception Perception { get; private set; }
    public NpcHealthService Health { get; private set; }
    public NpcDefenseService Defense { get; private set; }
    public NpcTacticsService Tactics { get; private set; }
    public NavMeshAgent Agent { get; private set; }

    private NpcBaseState _currentState;
    private bool _wasInCombat;

    /// <summary>Текущее состояние NPC (для диагностики и внешних систем).</summary>
    public NpcBaseState CurrentState => _currentState;

    public void Initialize(NpcController controller)
    {
        Controller = controller;
        Animator = GetComponentInChildren<Animator>();
        AnimationController = GetComponent<NpcAnimationController>();
        Combat = GetComponent<NpcCombatService>();
        Perception = GetComponent<NpcPerception>();
        Health = GetComponent<NpcHealthService>();
        Defense = GetComponent<NpcDefenseService>();
        Tactics = GetComponent<NpcTacticsService>();
        Agent = GetComponent<NavMeshAgent>();

        Defense?.Initialize(controller.Data);
        Tactics?.Initialize(controller.Data);

        TransitionToState(new NpcIdleState(this));
        EventBus.Subscribe(this);
    }

    private void Update()
    {
        _currentState?.Update();
    }

    private void FixedUpdate()
    {
        _currentState?.FixedUpdate();
    }

    public void TransitionToState(NpcBaseState newState)
    {
        if (!enabled) return;

        _currentState?.Exit();
        _currentState = newState;
        _currentState?.Enter();

        // Уведомление подписчиков при смене боевого статуса
        bool inCombat = _currentState?.IsCombat ?? false;
        if (inCombat != _wasInCombat)
        {
            _wasInCombat = inCombat;
            EventBus.RaiseEvent<INpcCombatStateChangedSubscriber>(
                s => s.OnNpcCombatStateChanged(new NpcCombatStateChangedEvent(this, inCombat)));
        }
    }

    public void OnParryEvent(ParrySuccessEvent parryEvent)
    {
        // targetParry — GameObject атакующего, чей удар был парирован.
        // Стаггер получает только тот NPC, который реально атаковал.
        // Нельзя сравнивать transform.root: у NPC под общим родителем
        // (спавнер/арена) root совпадает у всех → стаггерили всех сразу.
        if (parryEvent.targetParry == null || Controller == null) return;
        Transform attacker = parryEvent.targetParry.transform;
        if (attacker != Controller.transform && !attacker.IsChildOf(Controller.transform)) return;

        TransitionToState(new NpcStaggerState(this));
        Debug.Log($"[NpcStateMachine] {Controller.name} получил стаггер от парирования!");
    }

    void OnDestroy()
    {
        // NPC уничтожен в бою — снять боевой статус
        if (_wasInCombat)
        {
            _wasInCombat = false;
            EventBus.RaiseEvent<INpcCombatStateChangedSubscriber>(
                s => s.OnNpcCombatStateChanged(new NpcCombatStateChangedEvent(this, false)));
        }
        EventBus.Unsubscribe(this);
    }
}
