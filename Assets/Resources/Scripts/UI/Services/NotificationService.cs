using EventBusSystem;
using System;
using UnityEngine;

public class NotificationService : BaseService, INotificationService,
    IXPChangedEventSubscriber, ILevelUpEventSubscriber, IInventoryChangedEventSubscriber
{
    protected override Type GetServiceType() => typeof(INotificationService);
    private IAudioService _audioService;
    private IAudioService Audio => _audioService ??= ServiceLocator.Instance.GetService<IAudioService>();

    private void Start()
    {
        EventBus.Subscribe(this);
        _audioService = ServiceLocator.Instance.GetService<AudioService>();
    }

    private void OnDestroy()
    {
        EventBus.Unsubscribe(this);
        base.OnDestroy();
    }

    public void Notify(NotificationType type, string title, string message)
    {
        EventBus.RaiseEvent<INotificationAddedEventSubscriber>(s => s.OnNotificationAdded(
            new NotificationAddedEvent(new NotificationData(type, title, message))));
    }

    public void OnXPChanged(XPChangedEvent evt)
    {
        Notify(NotificationType.XP, "Опыт", $"Вы стали умнее на {evt.AmountGained} очков");
    }

    public void OnLevelUp(LevelUpEvent evt)
    {
        Notify(NotificationType.LevelUp, "Повышение уровня",
            $"Вы достигли {evt.NewLevel} уровня! +{evt.SkillPointsGranted} очко навыков");
        Audio.Play("ui_level_up");
    }

    public void OnInventoryChanged(InventoryChangedEvent evt)
    {
        switch (evt.Type)
        {
            case InventoryChangedEvent.ChangeType.Added:
                Notify(NotificationType.Info, "Предмет подобран",
                $"{evt.Item.itemName}");
                break;
        }
        
    }
}
