using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// View меню игры. Кнопки привязываются к командам GameMenuViewModel.
/// </summary>
public class GameMenuView : BaseView<GameMenuViewModel>
{
    [Header("Buttons")]
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button quitToMenuButton;
    [SerializeField] private Button quitGameButton;

    protected override void SetupBindings()
    {
        if (resumeButton != null) resumeButton.onClick.AddListener(OnResumeClicked);
        if (settingsButton != null) settingsButton.onClick.AddListener(OnSettingsClicked);
        if (quitToMenuButton != null) quitToMenuButton.onClick.AddListener(OnQuitToMenuClicked);
        if (quitGameButton != null) quitGameButton.onClick.AddListener(OnQuitGameClicked);
    }

    public override void Unbind()
    {
        if (resumeButton != null) resumeButton.onClick.RemoveListener(OnResumeClicked);
        if (settingsButton != null) settingsButton.onClick.RemoveListener(OnSettingsClicked);
        if (quitToMenuButton != null) quitToMenuButton.onClick.RemoveListener(OnQuitToMenuClicked);
        if (quitGameButton != null) quitGameButton.onClick.RemoveListener(OnQuitGameClicked);

        base.Unbind();
    }

    protected override void OnPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) { }

    private void OnResumeClicked() => ViewModel?.ResumeCommand.Execute(null);
    private void OnSettingsClicked() => ViewModel?.OpenSettingsCommand.Execute(null);
    private void OnQuitToMenuClicked() => ViewModel?.QuitToMainMenuCommand.Execute(null);
    private void OnQuitGameClicked() => ViewModel?.QuitGameCommand.Execute(null);
}
