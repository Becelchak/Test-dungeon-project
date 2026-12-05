using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Реестр музыкальных профилей по локациям.
/// </summary>
[CreateAssetMenu(fileName = "MusicDatabase", menuName = "Audio/Music Database")]
public class MusicDatabase : ScriptableObject
{
    public List<MusicProfileData> profiles = new List<MusicProfileData>();

    private Dictionary<MusicLocation, MusicProfileData> _byLocation;

    public MusicProfileData Get(MusicLocation location)
    {
        if (_byLocation == null)
        {
            _byLocation = new Dictionary<MusicLocation, MusicProfileData>();
            foreach (var p in profiles)
            {
                if (p == null) continue;
                if (!_byLocation.ContainsKey(p.location))
                    _byLocation.Add(p.location, p);
            }
        }
        return _byLocation.TryGetValue(location, out var profile) ? profile : null;
    }
}
