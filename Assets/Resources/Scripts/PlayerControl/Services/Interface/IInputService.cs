using System;
using UnityEngine;
using UnityEngine.InputSystem;

public interface IInputService
{
    event Action<Vector2> OnMove;
    event Action OnAttack;
    event Action OnInteract;
    event Action OnJump;
    event Action OnDodge;
    event Action OnSubmit;
    event Action<bool> OnSprint;
    event Action<int> OnSwitchWeaponSlot;
    event Action<bool> OnBlock;
    event Action OnParry;
    event Action OnChangeCombatStyle;
    event Action OnOpenInventory;
    event Action OnOpenSkills;
    event Action OnCancel;
    event Action OnLeftClick;

    InputAction _moveAction { get; set; }
    InputAction _jumpAction { get; set; }
    InputAction _dodgeAction { get; set; }
    InputAction _sprintAction { get; set; }
    InputAction _attackAction { get; set; }
    InputAction _interactAction { get; set; }
    InputAction _submitAction { get; set; }
    InputAction _switchWeaponSlotAction { get; set; }
    InputAction _blockAction { get; set; }
    InputAction _parryAction { get; set; }
    InputAction _changeCombatStyleAction { get; set; }
    InputAction _openInventory {  get; set; }
    InputAction _closeAction { get; set; }

    InputAction _changeEquipItemStatus {  get; set; }
    InputAction _leftClickAction { get; set; }

    bool IsUnequipPressed { get; set; }
    bool IsEquipPressed { get; set; }

    Vector2 GetMovementInput();
    void EnableAllInput();
    void DisableAllInput();
    void SetGameplayInputActive(bool status);
    Vector3 GetMouseWorldDirection(Camera cam, Transform playerTransform, float planeY = 0f);
}
