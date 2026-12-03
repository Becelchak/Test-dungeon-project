using Cysharp.Threading.Tasks;
using System.Windows.Input;
using UnityEngine;

/// <summary>
/// ViewModel меню игры (пауза). Команды: продолжить, настройки (заглушка),
/// выход в главное меню, выход из игры.
/// </summary>
public class GameMenuViewModel : BaseViewModel
{
    /// <summary>
    /// Имя сцены главного меню. Заменить на реальное имя, когда сцена будет создана.
    /// </summary>
    public const string MainMenuSceneName = "MainMenu";

    public ICommand ResumeCommand { get; private set; }
    public ICommand OpenSettingsCommand { get; private set; }
    public ICommand QuitToMainMenuCommand { get; private set; }
    public ICommand QuitGameCommand { get; private set; }

    public GameMenuViewModel()
    {
        ResumeCommand = new RelayCommand(Resume);
        OpenSettingsCommand = new RelayCommand(OpenSettings);
        QuitToMainMenuCommand = new RelayCommand(QuitToMainMenu);
        QuitGameCommand = new RelayCommand(QuitGame);
    }

    public override void Initialize() { }

    public override void Cleanup() { }

    private void Resume()
    {
        // ToggleGameMenu при открытом меню закрывает его
        ServiceLocator.Instance.GetService<IUIManagerService>()?.ToggleGameMenu();
    }

    private void OpenSettings()
    {
        // TODO: окно настроек (UILayer.Settings уже зарезервирован)
        Debug.Log("[GameMenu] Настройки — пока заглушка");
    }

    private void QuitToMainMenu()
    {
        ServiceLocator.Instance.GetService<ISaveService>()?.ForceSave();
        ServiceLocator.Instance.GetService<ISceneLoadingService>()
            ?.LoadSceneAsync(MainMenuSceneName, false).Forget();
    }

    private void QuitGame()
    {
        ServiceLocator.Instance.GetService<ISaveService>()?.ForceSave();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
