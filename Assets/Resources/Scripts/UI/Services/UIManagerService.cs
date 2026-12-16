﻿using System;
using System.Collections.Generic;
using UnityEngine;

public class UIManagerService : BaseService, IUIManagerService
{
    private struct OpenUiElement
    {
        public UILayer Layer;
        public Type ViewModelType;
        public Action CloseAction;
    }

    private IWindowService _windowService;
    private IInputService _input;
    private readonly Stack<OpenUiElement> _uiStack = new();

    protected override Type GetServiceType() => typeof(IUIManagerService);

    private void Start()
    {
        _windowService = ServiceLocator.Instance.GetService<IWindowService>();
        _input = ServiceLocator.Instance.GetService<IInputService>();

        _input.OnOpenInventory += ToggleInventory;
        _input.OnOpenSkills += ShowSkillsPanel;
        _input.OnCancel += OnCancelPressed;
    }

    /// <summary>ESC: закрывает верхнее окно, либо открывает меню игры.</summary>
    private void OnCancelPressed()
    {
        if (_uiStack.Count == 0) ToggleGameMenu();
        else CloseTop();
    }

    public void ToggleGameMenu()
    {
        if (_windowService.IsWindowOpen<GameMenuViewModel>())
        {
            CloseSpecificWindow<GameMenuViewModel>();
            return;
        }

        _windowService.ShowWindow<GameMenuViewModel>(UILayer.GameMenu);

        _uiStack.Push(new OpenUiElement
        {
            Layer = UILayer.GameMenu,
            ViewModelType = typeof(GameMenuViewModel),
            CloseAction = () => _windowService.CloseWindow<GameMenuViewModel>()
        });

        SetGameplayControlsEnabled(false);
        UpdatePauseState();
    }

    /// <summary>Пауза активна, пока открыто меню игры.</summary>
    private void UpdatePauseState()
    {
        Time.timeScale = _windowService.IsWindowOpen<GameMenuViewModel>() ? 0f : 1f;
    }

    public void ToggleInventory()
    {
        if (_windowService.IsWindowOpen<InventoryViewModel>())
        {
            CloseSpecificWindow<InventoryViewModel>();
            CloseSpecificWindow<EquipmentViewModel>();
            CloseSpecificWindow<ContextMenuViewModel>();
        }
        else
        {
            // Открыть через WindowService, регистрируя операцию в стек UIManager
            _windowService.ShowWindow<InventoryViewModel>(UILayer.InventoryGroup);
            _windowService.ShowWindow<EquipmentViewModel>(UILayer.InventoryGroup);

            _uiStack.Push(new OpenUiElement
            {
                Layer = UILayer.InventoryGroup,
                ViewModelType = typeof(InventoryViewModel),
                CloseAction = () => _windowService.CloseWindow<InventoryViewModel>()
            });

            _uiStack.Push(new OpenUiElement
            {
                Layer = UILayer.InventoryGroup,
                ViewModelType = typeof(EquipmentViewModel),
                CloseAction = () => _windowService.CloseWindow<EquipmentViewModel>()
            });

            SetGameplayControlsEnabled(false);
        }
    }

    public void ShowSkillsPanel()
    {
        if (_windowService.IsWindowOpen<SkillsPanelViewModel>())
        {
            CloseSpecificWindow<SkillsPanelViewModel>();
        }
        else
        {
            _windowService.ShowWindow<SkillsPanelViewModel>(UILayer.Skills);

            _uiStack.Push(new OpenUiElement
            {
                Layer = UILayer.Skills,
                ViewModelType = typeof(SkillsPanelViewModel),
                CloseAction = () => _windowService.CloseWindow<SkillsPanelViewModel>()
            });

            SetGameplayControlsEnabled(false);
        }
    }

    public void CloseTop()
    {
        if (_uiStack.Count == 0) return;

        var topUi = _uiStack.Pop();
        topUi.CloseAction?.Invoke();
        
        if (_uiStack.Count == 0)
        {
            SetGameplayControlsEnabled(true);
        }
        UpdatePauseState();
    }

    private void CloseSpecificWindow<TViewModel>() where TViewModel : class, IViewModel
    {
        // Реализация быстрого закрытия конкретного окна,
        // даже если поверх инвентаря открыто что-то еще.
        // Пересборка стека без этого окна.
        var tempStack = new List<OpenUiElement>();
        bool found = false;

        while (_uiStack.Count > 0)
        {
            var element = _uiStack.Pop();
            if (element.ViewModelType == typeof(TViewModel))
            {
                element.CloseAction?.Invoke();
                found = true;
                break;
            }
            tempStack.Add(element);
        }

        for (int i = tempStack.Count - 1; i >= 0; i--)
        {
            _uiStack.Push(tempStack[i]);
        }

        if (_uiStack.Count == 0) SetGameplayControlsEnabled(true);
        UpdatePauseState();
    }

    private void SetGameplayControlsEnabled(bool enabled)
    {
        _input.SetGameplayInputActive(enabled);
    }

    public void OpenWindow(UILayer layer)
    {
        throw new NotImplementedException();
    }

    public bool IsAnyUIOpen => _uiStack.Count > 0;
}

public enum UILayer
{
    None = 0,
    InventoryGroup = 10,
    GameMenu = 20,
    Settings = 21,
    Skills = 30,
    Dialogue = 50,
    ContextMenu = 60,
    SystemMenu = 100,
    LoadingScreen = 200,
}
