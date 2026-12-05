using UnityEngine;

[CreateAssetMenu(menuName = "Progression/CharacterClassData")]
public class CharacterClassData : ScriptableObject
{
    public int ClassBaseHP;
    public int ClassBaseMana;
    public int ClassBaseStamina;
    [Tooltip("Базовая высота прыжка")]
    public float baseJumpHeight = 2.5f;
}
