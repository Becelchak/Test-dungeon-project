using EventBusSystem;
using SceneLoad;
using UnityEngine;

/// <summary>
/// ViewModel плашки загрузки сцен. Подписывается на события
/// SceneLoadingService и транслирует их в биндинги View:
/// IsVisible — показ/скрытие, Progress — заполнение полосы.
/// </summary>
public class LoadingScreenViewModel : BaseViewModel,
    ISceneLoadStartedSubscriber,
    ISceneLoadProgressSubscriber,
    ISceneLoadCompletedSubscriber
{
    private bool _isVisible;
    public bool IsVisible
    {
        get => _isVisible;
        private set => SetProperty(ref _isVisible, value);
    }

    private float _progress;
    public float Progress
    {
        get => _progress;
        private set => SetProperty(ref _progress, value);
    }

    public override void Initialize()
    {
        EventBus.Subscribe(this);
        IsVisible = true;
        Progress = 0f;
    }

    public override void Cleanup()
    {
        EventBus.Unsubscribe(this);
        IsVisible = false;
        Progress = 0f;
    }

    public void OnSceneLoadStarted(string sceneName)
    {
        IsVisible = true;
        Progress = 0f;
    }

    public void OnSceneLoadProgress(float progress)
    {
        Progress = Mathf.Clamp01(progress);
    }

    public void OnSceneLoadCompleted(string sceneName)
    {
        IsVisible = false;
    }
}
