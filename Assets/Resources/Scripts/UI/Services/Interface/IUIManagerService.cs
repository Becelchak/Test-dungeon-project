
public interface IUIManagerService
{
    //void OpenInventory();
    //void CloseTop();
    void ToggleInventory();
    /// <summary>Открыть/закрыть меню игры (пауза).</summary>
    void ToggleGameMenu();
    void OpenWindow(UILayer layer);
    void CloseTop();
    bool IsAnyUIOpen { get; }
}
