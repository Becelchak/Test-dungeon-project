using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Реестр доступных архетипов персонажей.
/// </summary>
[CreateAssetMenu(fileName = "ArchetypeDatabase", menuName = "Game/Archetype Database")]
public class ArchetypeDatabase : ScriptableObject
{
    [Header("Registered Archetypes")]
    [SerializeField] private List<ArchetypeData> allArchetypes = new List<ArchetypeData>();

    private Dictionary<string, ArchetypeData> _byId;

    public IReadOnlyList<ArchetypeData> All
    {
        get
        {
            EnsureIndex();
            return allArchetypes;
        }
    }

    public ArchetypeData Get(string archetypeId)
    {
        EnsureIndex();
        return _byId.TryGetValue(archetypeId, out var data) ? data : null;
    }

    private void EnsureIndex()
    {
        if (_byId != null) return;
        _byId = new Dictionary<string, ArchetypeData>();
        foreach (var a in allArchetypes)
        {
            if (a == null || string.IsNullOrEmpty(a.archetypeId)) continue;
            if (!_byId.ContainsKey(a.archetypeId))
                _byId.Add(a.archetypeId, a);
        }
    }

    [ContextMenu("Refresh Database")]
    public void RefreshDatabase()
    {
#if UNITY_EDITOR
        allArchetypes.Clear();
        string[] guids = UnityEditor.AssetDatabase.FindAssets("t:ArchetypeData");
        foreach (string guid in guids)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            var archetype = UnityEditor.AssetDatabase.LoadAssetAtPath<ArchetypeData>(path);
            if (archetype != null && !string.IsNullOrEmpty(archetype.archetypeId))
                allArchetypes.Add(archetype);
        }
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[ArchetypeDatabase] Обновлено! Архетипов: {allArchetypes.Count}");
#endif
    }
}
