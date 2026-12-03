﻿using Cysharp.Threading.Tasks;
using EventBusSystem;
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using SceneLoad;

public class SceneLoadingService : BaseService, ISceneLoadingService
{
    [Tooltip("Минимальное время демонстрации экрана загрузки")]
    [SerializeField] private double minDisplayTime;
    private AsyncOperation _currentOperation;
    public bool IsLoading => _currentOperation != null;
    private IAIService _aiService;

    protected override Type GetServiceType() => typeof(ISceneLoadingService);

    /// <summary>
    /// Загрузка сцены с честным прогрессом:
    /// 0.0–0.9 — загрузка ресурсов сцены (AsyncOperation.progress),
    /// 0.9–1.0 — активация сцены и пост-загрузка (LLM, если needLoadLLM).
    /// OnSceneLoadCompleted стреляет только после полной активации.
    /// </summary>
    public async UniTask LoadSceneAsync(string sceneName, bool needLoadLLM, Action<float> onProgress = null, Action onComplete = null)
    {
        if (IsLoading) return;

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        // Оповещаем UI
        EventBus.RaiseEvent<ISceneLoadStartedSubscriber>(s => s.OnSceneLoadStarted(sceneName));

        _currentOperation = SceneManager.LoadSceneAsync(sceneName);
        _currentOperation.allowSceneActivation = false;

        // Фаза 1: загрузка ресурсов сцены (AsyncOperation.progress идёт до 0.9)
        while (_currentOperation.progress < 0.9f)
        {
            float progress = Mathf.Clamp01(_currentOperation.progress / 0.9f) * 0.9f;
            onProgress?.Invoke(progress);
            EventBus.RaiseEvent<ISceneLoadProgressSubscriber>(s => s.OnSceneLoadProgress(progress));
            await UniTask.Yield();
        }

        // Фаза 2: активация сцены — Awake/OnEnable/Start новой сцены
        _currentOperation.allowSceneActivation = true;
        await _currentOperation.ToUniTask(cancellationToken: this.GetCancellationTokenOnDestroy());

        // Фаза 3: пост-загрузка (LLM-модель и пр.) — отображается как 0.9–1.0
        if (needLoadLLM)
        {
            _aiService ??= ServiceLocator.Instance.GetService<IAIService>();
            if (_aiService is AIClient aiClient)
            {
                var llmProgress = new Progress<float>(p =>
                {
                    float mapped = 0.9f + Mathf.Clamp01(p) * 0.1f;
                    onProgress?.Invoke(mapped);
                    EventBus.RaiseEvent<ISceneLoadProgressSubscriber>(s => s.OnSceneLoadProgress(mapped));
                });
                await aiClient.LoadModelAsync(llmProgress);
            }
        }

        // Гарантируем минимальное время показа экрана загрузки.
        // ignoreTimeScale — пауза (меню игры) не должна вешать загрузку.
        float remaining = (float)(minDisplayTime - stopwatch.Elapsed.TotalSeconds);
        if (remaining > 0f)
            await UniTask.Delay(TimeSpan.FromSeconds(remaining), ignoreTimeScale: true);

        onProgress?.Invoke(1f);
        EventBus.RaiseEvent<ISceneLoadProgressSubscriber>(s => s.OnSceneLoadProgress(1f));

        _currentOperation = null;
        EventBus.RaiseEvent<ISceneLoadCompletedSubscriber>(s => s.OnSceneLoadCompleted(sceneName));
        onComplete?.Invoke();
    }

    //private async UniTask TrackProgressAsync(Action<float> onProgress)
    //{
    //    while (_currentOperation.progress < 0.9f)
    //    {
    //        float progress = Mathf.Clamp01(_currentOperation.progress / 0.9f);

    //        onProgress?.Invoke(progress);
    //        EventBus.RaiseEvent<ISceneLoadProgressSubscriber>(s => s.OnSceneLoadProgress(progress));

    //        await UniTask.Yield();
    //    }

    //    onProgress?.Invoke(1f);
    //    EventBus.RaiseEvent<ISceneLoadProgressSubscriber>(s => s.OnSceneLoadProgress(1f));

    //    //_currentOperation.allowSceneActivation = true;
    //    await _currentOperation;
    //}

    public void CancelLoading()
    {
        _currentOperation = null;
    }
}