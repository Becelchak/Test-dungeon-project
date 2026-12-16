﻿using System.Collections.Generic;
using System;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public struct LayerContainer
{
    public UILayer layer;
    public Transform containerTransform;
}
public class WindowService : BaseService, IWindowService
{
    [Header("Window Prefabs")]
    [SerializeField] private GameObject aiDialoguePrefab;
    [SerializeField] private GameObject classicalDialoguePrefab;
    [SerializeField] private GameObject inventoryPrefab;
    [SerializeField] private GameObject equipmentPrefab;
    [SerializeField] private GameObject loadingScreenPrefab;
    [SerializeField] private GameObject contextMenuPrefab;
    [SerializeField] private GameObject skillsPanelPrefab;
    [SerializeField] private GameObject gameMenuPrefab;


    private Dictionary<Type, GameObject> _openWindows = new Dictionary<Type, GameObject>();
    private readonly Dictionary<UILayer, Transform> _cachedContainers = new();
    private Transform _windowsParent;
    private Transform _persistentUILayer;

    protected override Type GetServiceType() => typeof(IWindowService);

    private void Start()
    {
        _windowsParent = GameObject.Find("DialogueWindows")?.transform;
        if (_windowsParent == null)
        {
            _windowsParent = GameObject.Find("Canvas UI")?.transform;
        }
        EnsurePersistentLayer();
        _cachedContainers[UILayer.LoadingScreen] = _persistentUILayer;
    }

    /// <summary>
    /// Персистентный canvas для окон, которые должны переживать
    /// смену сцены (экран загрузки). WindowService находится на
    /// DontDestroyOnLoad-объекте ServiceLocator, поэтому дочерний
    /// canvas тоже не уничтожается при LoadSceneMode.Single.
    /// </summary>
    private void EnsurePersistentLayer()
    {
        if (_persistentUILayer != null) return;

        var go = new GameObject("PersistentUILayer");
        go.transform.SetParent(transform, false);

        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;

        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        _persistentUILayer = go.transform;
    }

    public void RegisterSceneLayers(List<LayerContainer> newLayers)
    {
        _cachedContainers.Clear();

        foreach (var config in newLayers)
        {
            if (config.containerTransform != null)
            {
                _cachedContainers[config.layer] = config.containerTransform;
            }
        }

        // Персистентный слой не перекрывается сценовыми регистрациями
        if (_persistentUILayer == null) EnsurePersistentLayer();
        _cachedContainers[UILayer.LoadingScreen] = _persistentUILayer;

        Debug.Log($"[WindowService] Успешно зарегистрировано слоев для новой сцены: {_cachedContainers.Count}");
    }
    public void UnregisterSceneLayers()
    {
        _cachedContainers.Clear();
        if (_persistentUILayer != null)
            _cachedContainers[UILayer.LoadingScreen] = _persistentUILayer;
    }

    public GameObject ShowWindow<TViewModel>(UILayer layer, Action<TViewModel> onBeforeBind = null) where TViewModel : class, IViewModel
    {
        var vmType = typeof(TViewModel);
        if (_openWindows.ContainsKey(vmType))
        {
            Debug.LogWarning($"[WindowService] Окно с ViewModel {vmType.Name} уже открыто!");
            return _openWindows[vmType];
        }

        if (!_cachedContainers.TryGetValue(layer, out var parentTransform))
        {
            Debug.LogError($"[WindowService] Контейнер для слоя {layer} не назначен в инспекторе!");
            parentTransform = _windowsParent;
        }

        GameObject prefab = GetPrefabByViewModelType(vmType);
        if (prefab == null) return null;

        var windowObj = Instantiate(prefab, parentTransform);
        TViewModel viewModel = CreateViewModelInstance<TViewModel>();
        // Дается возможность внешней системе настроить ViewModel до биндинга (например, передать npcId)
        onBeforeBind?.Invoke(viewModel);
        viewModel.Initialize();

        var allViews = windowObj.GetComponentsInChildren<IView>();
        bool viewBound = false;
        foreach (var view in allViews)
        {
            // Проверка View под конкретную TViewModel.
            var viewType = view.GetType();
            var baseType = viewType.BaseType;

            while (baseType != null && baseType != typeof(object))
            {
                if (baseType.IsGenericType && baseType.GetGenericTypeDefinition() == typeof(BaseView<>))
                {
                    var targetViewModelType = baseType.GetGenericArguments()[0];

                    // Если тип ViewModel, совпадает с View - значит можно работать дальше
                    if (targetViewModelType == vmType)
                    {
                        view.Bind(viewModel);
                        viewBound = true;
                        break;
                    }
                }
                baseType = baseType.BaseType;
            }

            if (viewBound) break;
        }

        if (!viewBound)
        {
            Debug.LogError($"[WindowService] На префабе не найдено подходящей View для обработки ViewModel: {vmType.Name}!");
        }


        _openWindows[vmType] = windowObj;
        Audio?.Play("ui_window_open");
        return windowObj;
    }

    private IAudioService _audioService;
    private IAudioService Audio => _audioService ??= ServiceLocator.Instance.GetService<IAudioService>();

    private GameObject GetPrefabByViewModelType(Type type)
    {
        if (type == typeof(InventoryViewModel)) return inventoryPrefab;
        if (type == typeof(EquipmentViewModel)) return equipmentPrefab;
        if (type == typeof(AIDialogueViewModel)) return aiDialoguePrefab;
        if (type == typeof(ClassicalDialogueViewModel)) return classicalDialoguePrefab;
        if (type == typeof(ContextMenuViewModel)) return contextMenuPrefab;
        if (type == typeof(SkillsPanelViewModel)) return skillsPanelPrefab;
        if (type == typeof(GameMenuViewModel)) return gameMenuPrefab;
        if (type == typeof(LoadingScreenViewModel)) return loadingScreenPrefab;

        Debug.LogError($"[WindowService] Не найден префаб для типа ViewModel: {type.Name}");
        return null;
    }

    private TViewModel CreateViewModelInstance<TViewModel>() where TViewModel : class, IViewModel
    {
        // Создаем экземпляр ViewModel (требуется пустой конструктор)
        return Activator.CreateInstance<TViewModel>();
    }

    public void CloseWindow<TViewModel>() where TViewModel : class, IViewModel
    {
        var type = typeof(TViewModel);
        if (_openWindows.TryGetValue(type, out var window))
        {
            var view = window.GetComponentInChildren<IView>();
            view?.Unbind();

            Destroy(window);
            _openWindows.Remove(type);
            Audio?.Play("ui_window_close");
        }
    }

    public bool IsWindowOpen<TViewModel>() where TViewModel : class, IViewModel
    {
        return _openWindows.ContainsKey(typeof(TViewModel));
    }

    //public void ShowAIDialogue(string npcId)
    //{
    //    if (_openWindows.ContainsKey(typeof(AIDialogueViewModel)))
    //    {
    //        Debug.LogWarning("AI Dialogue window already open");
    //        return;
    //    }

    //    // Создаем общий лог для всех диалогов
    //    var logViewModel = new DialogueLogViewModel();
    //    var aiViewModel = new AIDialogueViewModel(npcId, logViewModel);

    //    var windowObj = Instantiate(AiDialogueWindowPrefab, _windowsParent);
    //    var view = windowObj.GetComponent<AIDialogueView>();

    //    if (view != null)
    //    {
    //        view.Bind(aiViewModel);
    //        _openWindows[typeof(AIDialogueViewModel)] = windowObj;
    //    }
    //}

    //public void ShowClassicalDialogue(string dialogueId)
    //{
    //    var logViewModel = new DialogueLogViewModel();
    //    var classicalViewModel = new ClassicalDialogueViewModel(dialogueId, logViewModel);

    //    if (_openWindows.ContainsKey(typeof(ClassicalDialogueViewModel)))
    //    {
    //        Debug.LogWarning("Classical Dialogue window already open");
    //        return;
    //    }

    //    if (ClassicalDialogueWindowPrefab == null)
    //    {
    //        Debug.LogError("Classical Dialogue Window Prefab not assigned!");
    //        return;
    //    }

    //    var windowObj = Instantiate(ClassicalDialogueWindowPrefab, _windowsParent);
    //    var view = windowObj.GetComponent<ClassicalDialogueView>();

    //    if (view != null)
    //    {
    //        view.Bind(classicalViewModel);
    //        _openWindows[typeof(ClassicalDialogueViewModel)] = windowObj;
    //    }
    //    else
    //    {
    //        Debug.LogError("ClassicalDialogueView component not found on prefab!");
    //        Destroy(windowObj);
    //    }
    //}

    //public void ShowLoadingScreen()
    //{
    //    if (_openWindows.ContainsKey(typeof(LoadingScreenUI)))
    //    {
    //        Debug.LogWarning("Loading Screen already open");
    //        return;
    //    }

    //    if (LoadScreenPrefab == null)
    //    {
    //        Debug.LogError("Loading Screen Prefab not assigned!");
    //        return;
    //    }

    //    var windowObj = Instantiate(LoadScreenPrefab, _windowsParent);
    //}

    //public void ShowInventoryGroup()
    //{
    //    if(InventoryGroup == null)
    //    {
    //        Debug.LogError("InventoryGroup Prefab not assigned!");
    //        return;
    //    }

    //    if (_openWindows.ContainsKey(typeof(InventoryViewModel)))
    //    {
    //        Debug.LogWarning("InventoryGroup already open");
    //        return;
    //    }

    //    var inventoryViewModel = new InventoryViewModel();
    //    var windowObj = Instantiate(InventoryGroup, _windowsParent);
    //    var view = windowObj.GetComponentInChildren<InventoryView>();

    //    if (view != null)
    //    {
    //        view.Bind(inventoryViewModel);
    //        _openWindows[typeof(InventoryViewModel)] = windowObj;
    //    }
    //    else
    //    {
    //        Debug.LogError("ClassicalDialogueView component not found on prefab!");
    //        Destroy(windowObj);
    //    }
    //}

    //public void CloseWindow<T>() where T : IViewModel
    //{
    //    if (_openWindows.TryGetValue(typeof(T), out var window))
    //    {
    //        Destroy(window);
    //        _openWindows.Remove(typeof(T));
    //    }
    //}

    //public bool IsWindowOpen<T>() where T : IViewModel
    //{
    //    return _openWindows.ContainsKey(typeof(T));
    //}
}