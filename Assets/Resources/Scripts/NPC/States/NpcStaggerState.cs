﻿using System;
using UnityEngine;
using Random = UnityEngine.Random;

public class NpcStaggerState : NpcBaseState
{
    public override bool IsCombat => true;

    private double timer = 0f;
    public NpcStaggerState(NpcStateMachine machine) : base(machine) { }

    public override void Enter()
    {
        base.Enter();
        Machine.Combat.EndAttack();
        Machine.AnimationController.SetStagger(true);
        timer = CalculateStaggerTime();
    }

    public override void Update()
    {
        if (timer <= 0)
            // Возврат в Idle: состояние само решит — догнать, атаковать или реагировать тактически
            Machine.TransitionToState(new NpcIdleState(Machine));
        timer -= Time.deltaTime;
    }
    
    public double CalculateStaggerTime()
    {
        return Random.Range(Data.minStaggerTime, Data.maxStaggerTime);
    }

    public override void Exit() 
    {
        Machine.AnimationController.SetStagger(false);
        base.Exit();
    }
}
