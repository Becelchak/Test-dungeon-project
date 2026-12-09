using EventBusSystem;

/// <summary>
/// Событие смены боевого состояния NPC.
/// InCombat = true, когда NPC вошёл в боевое состояние (преследование/атака/блок и т.п.),
/// false — когда вернулся в небоевое (idle и т.п.) или уничтожен.
/// Используется, в частности, музыкальной подсистемой для перехода в боевой трек.
/// </summary>
public class NpcCombatStateChangedEvent
{
    public NpcStateMachine Npc { get; }
    public bool InCombat { get; }

    public NpcCombatStateChangedEvent(NpcStateMachine npc, bool inCombat)
    {
        Npc = npc;
        InCombat = inCombat;
    }
}

public interface INpcCombatStateChangedSubscriber : IGlobalSubscriber
{
    void OnNpcCombatStateChanged(NpcCombatStateChangedEvent evt);
}
