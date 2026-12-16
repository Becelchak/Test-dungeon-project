using System.Collections;
using System.ComponentModel;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// View плашки загрузки. Управляет CanvasGroup (показ/плавное
/// скрытие) и полосой прогресса по свойствам LoadingScreenViewModel.
/// После затухания сама закрывает окно через IWindowService.
/// </summary>
public class LoadingScreenView : BaseView<LoadingScreenViewModel>
{
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private Image progressImageSlider;
    [SerializeField] private float fadeDuration = 0.5f;

    private Coroutine _fadeRoutine;

    private void Awake()
    {
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
    }

    protected override void SetupBindings()
    {
        ApplyAlpha(ViewModel.IsVisible ? 1f : 0f);
        if (progressImageSlider != null)
            progressImageSlider.fillAmount = ViewModel.Progress;
    }

    protected override void OnPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(LoadingScreenViewModel.Progress):
                if (progressImageSlider != null)
                    progressImageSlider.fillAmount = ViewModel.Progress;
                break;
            case nameof(LoadingScreenViewModel.IsVisible):
                ApplyVisibility(ViewModel.IsVisible);
                break;
        }
    }

    private void ApplyVisibility(bool visible)
    {
        if (_fadeRoutine != null)
            StopCoroutine(_fadeRoutine);
        _fadeRoutine = StartCoroutine(FadeRoutine(visible ? 1f : 0f));
    }

    private IEnumerator FadeRoutine(float targetAlpha)
    {
        float startAlpha = canvasGroup.alpha;
        float time = 0f;

        while (time < fadeDuration)
        {
            time += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, time / fadeDuration);
            yield return null;
        }

        ApplyAlpha(targetAlpha);
        _fadeRoutine = null;

        // Полностью скрылись — закрываем окно через сервис
        if (targetAlpha <= 0f)
        {
            ServiceLocator.Instance?.GetService<IWindowService>()
                ?.CloseWindow<LoadingScreenViewModel>();
        }
    }

    private void ApplyAlpha(float alpha)
    {
        canvasGroup.alpha = alpha;
        canvasGroup.interactable = alpha > 0.5f;
        canvasGroup.blocksRaycasts = alpha > 0.5f;
    }
}
