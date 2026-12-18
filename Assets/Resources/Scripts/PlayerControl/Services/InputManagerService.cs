using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class InputManagerService : BaseService, IInputService
{
    private InputActionAsset _inputActions;
    public event Action<Vector2> OnMove;
    public event Action OnJump;
    public event Action OnDodge;
    public event Action OnAttack;
    public event Action OnInteract;
    public event Action OnSubmit;
    public event Action<bool> OnSprint;
    public event Action<int> OnSwitchWeaponSlot;
    public event Action<bool> OnBlock;
    public event Action OnParry;
    public event Action OnChangeCombatStyle;
    public event Action OnOpenInventory;
    public event Action OnOpenSkills;
    public event Action OnCancel;
    public event Action OnLeftClick;

    public InputAction _moveAction { get; set; }
    public InputAction _jumpAction { get; set; }
    public InputAction _dodgeAction { get; set; }
    public InputAction _attackAction { get; set; }
    public InputAction _interactAction { get; set; }
    public InputAction _submitAction { get; set; }
    public InputAction _sprintAction { get; set; }
    public InputAction _switchWeaponSlotAction { get; set; }
    public InputAction _blockAction { get; set; }
    public InputAction _parryAction { get; set; }
    public InputAction _changeCombatStyleAction { get; set; }
    public InputAction _openInventory {  get; set; }
    public InputAction _openSkills { get; set; }
    public InputAction _closeAction { get; set; }
    public InputAction _changeEquipItemStatus { get; set; }
    public InputAction _leftClickAction { get; set; }
    public bool IsUnequipPressed { get; set; }
    public bool IsEquipPressed { get; set; }

    private bool _gameplayInputBlocked = false;

    protected override Type GetServiceType() => typeof(IInputService);


    private void Awake()
    {
        base.Awake();
        _inputActions = InputSystem.actions;
        SetupCallbacks();
        EnableAllInput();
    }

    protected void Start()
    {
        Debug.Log("Start input");
    }

    private void SetupCallbacks()
    {
        _moveAction = _inputActions.FindAction("Move");
        _moveAction.performed += ctx => OnMove?.Invoke(ctx.ReadValue<Vector2>());
        _moveAction.canceled += ctx => OnMove?.Invoke(Vector2.zero);

        _jumpAction = _inputActions.FindAction("Jump");
        _jumpAction.performed += ctx =>
        {
            if (_gameplayInputBlocked) return;
            else OnJump?.Invoke();
        };
        _jumpAction.canceled += ctx => OnJump?.Invoke();

        _dodgeAction = _inputActions.FindAction("Roll");
        _dodgeAction.performed += ctx =>
        {
            if (_gameplayInputBlocked) return;
            else OnDodge?.Invoke();
        };
        _dodgeAction.canceled += ctx => OnDodge?.Invoke();

        _sprintAction = _inputActions.FindAction("Sprint");
        _sprintAction.performed += ctx =>
        {
            if (_gameplayInputBlocked) return;
            else OnSprint?.Invoke(true);
        };
        _sprintAction.canceled += ctx => OnSprint?.Invoke(false);

        _attackAction = _inputActions.FindAction("Attack");
        _attackAction.started += ctx =>
        {
            if (_gameplayInputBlocked) return;
            else OnAttack?.Invoke();
        };
        //_attackAction.canceled += ctx => OnAttack?.Invoke();

        _interactAction = _inputActions.FindAction("Interact");
        _interactAction.performed += ctx => 
        { 
            if (_gameplayInputBlocked) return; 
            else OnInteract?.Invoke(); 
        };

        _submitAction = _inputActions.FindAction("Submit");
        _submitAction.performed += ctx => OnSubmit?.Invoke();

        _switchWeaponSlotAction = _inputActions.FindAction("SwitchSlots");
        if (_switchWeaponSlotAction != null && !_gameplayInputBlocked)
        {
            _switchWeaponSlotAction.performed += ctx =>
            {
                if (int.TryParse(ctx.control.displayName, out int slotNumber) && slotNumber >= 1 && slotNumber <= 3)
                    OnSwitchWeaponSlot?.Invoke(slotNumber - 1);
            };
        }

        _blockAction = _inputActions.FindAction("Block");
        if (_blockAction != null)
        {
            _blockAction.performed += ctx => OnBlock?.Invoke(true);
            _blockAction.canceled += ctx => OnBlock?.Invoke(false);
        }

        _parryAction = _inputActions.FindAction("Parry");
        if (_parryAction != null)
        {
            _parryAction.performed += ctx => OnParry?.Invoke();
        }

        _changeCombatStyleAction = _inputActions.FindAction("ChangeCombatStyle");
        if (_changeCombatStyleAction != null)
        {
            _changeCombatStyleAction.performed += ctx =>
            {
                if (_gameplayInputBlocked) return;
                else OnChangeCombatStyle?.Invoke();
            };
        }

        _openInventory = _inputActions.FindAction("OpenInventory");
        _openInventory.performed += ctx => OnOpenInventory?.Invoke();

        _openSkills = _inputActions.FindAction("OpenSkills");
        _openSkills.performed += ctx => OnOpenSkills?.Invoke();

        _closeAction = _inputActions.FindAction("Cancel");
        _closeAction.performed += ctx => OnCancel?.Invoke();

        _changeEquipItemStatus = _inputActions.FindAction("RightClick");
        if (_changeEquipItemStatus != null)
        {
            _changeEquipItemStatus.performed += ctx =>
            {
                IsUnequipPressed = true;
                IsEquipPressed = true;
            };
            _changeEquipItemStatus.canceled += ctx =>
            {
                IsUnequipPressed = false;
                IsEquipPressed = false;
            };
        }

        _leftClickAction = _inputActions.FindAction("Click");
        if (_leftClickAction != null)
        {
            _leftClickAction.performed += ctx => OnLeftClick?.Invoke();
        }
    }

    private bool _moveReadErrorLogged;

    public Vector2 GetMovementInput()
    {
        if (_moveAction == null)
        {
            // Действие могло потеряться после Disable/Enable ассета (переход между сценами)
            _moveAction = _inputActions?.FindAction("Move");
            if (_moveAction == null) return Vector2.zero;
        }
        try
        {
            var value = _moveAction.ReadValue<Vector2>();
            _moveReadErrorLogged = false;
            return value;
        }
        catch (System.Exception e)
        {
            if (!_moveReadErrorLogged)
            {
                _moveReadErrorLogged = true;
                Debug.LogWarning($"[InputManagerService] GetMovementInput failed: {e.GetType().Name}: {e.Message}");
            }
            _moveAction = null; // следующее чтение перерезолвит действие
            return Vector2.zero;
        }
    }

    public Vector3 GetMouseWorldDirection(Camera cam, Transform playerTransfrom, float planeY = 0f)
    {
        var ray = cam.ScreenPointToRay(Input.mousePosition);
        var plane = new Plane(Vector3.up, new Vector3(0, planeY, 0));
        if (plane.Raycast(ray, out float distance))
        {
            Vector3 point = ray.GetPoint(distance);
            Vector3 fromPlayer = point - playerTransfrom.position;
            fromPlayer.y = 0;
            return fromPlayer.normalized;
        }
        return playerTransfrom.forward;
    }

    public void SetGameplayInputActive(bool active)
    {
        _gameplayInputBlocked = !active;
        if (_gameplayInputBlocked)
        {
            OnBlock?.Invoke(false);
            OnSprint?.Invoke(false);
        }
        Debug.Log($"[InputManagerService] Игровой ввод активен: {active}");
    }

    public void EnableAllInput() => _inputActions.Enable();
    public void DisableAllInput()
    {
        _inputActions.Disable();
        Debug.Log("Off input");
    }

}
