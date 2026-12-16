using System.Collections.Generic;
using EventBusSystem;
using UnityEngine;

/// <summary>
/// Точка спавна врагов. Настраивается списком записей:
/// тип врага (префаб NPC), режим появления (один раз / конечное число / бесконечно
/// с респавном), задержка респавна и радиус разброса.
///
/// Убитые враги отслеживаются через IEnemyKilledEventSubscriber —
/// запись помечается мёртвой и, для режима Infinite, планируется респавн.
/// </summary>
public class EnemySpawnPoint : MonoBehaviour, IEnemyKilledEventSubscriber
{
    public enum SpawnMode
    {
        [Tooltip("Заспавнить один раз при старте")]
        Once = 0,
        [Tooltip("Заспавнить count раз суммарно, без респавна")]
        Finite = 1,
        [Tooltip("Поддерживать популяцию: респавнить убитых с задержкой")]
        Infinite = 2
    }

    [System.Serializable]
    public class SpawnEntry
    {
        [Tooltip("Подпись для инспектора/логов")]
        public string label = "Enemy";

        [Tooltip("Префаб NPC (с NpcController/NpcData внутри)")]
        public GameObject enemyPrefab;

        public SpawnMode mode = SpawnMode.Once;

        [Tooltip("Finite: сколько всего заспавнить. Infinite: максимум одновременно живых (0 = без лимита)")]
        public int count = 1;

        [Tooltip("Infinite: задержка перед респавном после смерти врага")]
        public float respawnDelay = 5f;

        [Tooltip("Случайное смещение точки спавна в радиусе (по XZ)")]
        public float scatterRadius = 0f;

        [Tooltip("Эффект при появлении врага (необязательно)")]
        public GameObject spawnEffect;
    }

    [Header("Записи спавна")]
    [SerializeField] private List<SpawnEntry> entries = new List<SpawnEntry>();

    [Tooltip("Спавнить сразу при старте точки")]
    [SerializeField] private bool spawnOnStart = true;

    [Tooltip("Случайный разворот по Y при спавне (иначе — вперёд от точки)")]
    [SerializeField] private bool randomYaw = true;


    private class EntryState
    {
        public int spawnedTotal;
        public int aliveCount;
        public float respawnTimer = -1f;
    }

    private class TrackedEnemy
    {
        public int entryIndex;
        public GameObject instance;
        public bool alive = true;
    }

    private readonly List<EntryState> _states = new List<EntryState>();
    private readonly List<TrackedEnemy> _tracked = new List<TrackedEnemy>();

    private void Awake()
    {
        for (int i = 0; i < entries.Count; i++)
            _states.Add(new EntryState());
    }

    private void Start()
    {
        if (spawnOnStart) SpawnInitial();
    }

    private void OnEnable() => EventBus.Subscribe(this);
    private void OnDisable() => EventBus.Unsubscribe(this);

    private void Update()
    {
        // Респавн для режима Infinite
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            var s = _states[i];
            if (e.mode != SpawnMode.Infinite || e.enemyPrefab == null) continue;
            if (s.respawnTimer < 0f) continue;

            s.respawnTimer -= Time.deltaTime;
            if (s.respawnTimer <= 0f)
            {
                s.respawnTimer = -1f;
                TrySpawn(i);
            }
        }
    }

    /// <summary>Начальный спавн всех записей.</summary>
    public void SpawnInitial()
    {
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (e.enemyPrefab == null) continue;

            switch (e.mode)
            {
                case SpawnMode.Once:
                    TrySpawn(i);
                    break;
                case SpawnMode.Finite:
                    for (int n = 0; n < Mathf.Max(0, e.count); n++)
                        TrySpawn(i);
                    break;
                case SpawnMode.Infinite:
                    FillInfinite(i);
                    break;
            }
        }
    }

    /// <summary>Дозаполняет Infinite-запись до лимита count (0 = один враг).</summary>
    private void FillInfinite(int index)
    {
        var e = entries[index];
        var s = _states[index];
        int limit = e.count > 0 ? e.count : 1;
        while (s.aliveCount < limit && TrySpawn(index)) { }
    }

    /// <summary>Спавнит одного врага записи, если режим позволяет.</summary>
    private bool TrySpawn(int index)
    {
        var e = entries[index];
        var s = _states[index];
        if (e.enemyPrefab == null) return false;

        if (e.mode == SpawnMode.Finite && s.spawnedTotal >= e.count) return false;
        if (e.mode == SpawnMode.Infinite)
        {
            int limit = e.count > 0 ? e.count : 1;
            if (s.aliveCount >= limit) return false;
        }

        var enemy = SpawnEnemy(e);
        if (enemy == null) return false;

        s.spawnedTotal++;
        s.aliveCount++;
        _tracked.Add(new TrackedEnemy { entryIndex = index, instance = enemy });
        return true;
    }

    /// <summary>
    /// Точка расширения: создание конкретного врага.
    /// Переопределяется в наследниках для полиморфного спавна.
    /// </summary>

    protected virtual GameObject SpawnEnemy(SpawnEntry entry)
    {
        Vector3 pos = transform.position;
        if (entry.scatterRadius > 0f)
        {
            Vector2 offset = Random.insideUnitCircle * entry.scatterRadius;
            pos += new Vector3(offset.x, 0f, offset.y);
        }

        Quaternion rot = randomYaw
            ? Quaternion.Euler(0f, Random.Range(0f, 360f), 0f)
            : Quaternion.LookRotation(transform.forward);

        var enemy = Instantiate(entry.enemyPrefab, pos, rot, transform);

        if (entry.spawnEffect != null)
            Instantiate(entry.spawnEffect, pos, Quaternion.identity);

        return enemy;
    }

    public void OnEnemyKilled(EnemyKilledEvent evt)
    {
        if (evt.Victim == null) return;

        for (int i = _tracked.Count - 1; i >= 0; i--)
        {
            var t = _tracked[i];
            if (t.instance != evt.Victim) continue;

            _tracked.RemoveAt(i);
            var s = _states[t.entryIndex];
            s.aliveCount = Mathf.Max(0, s.aliveCount - 1);

            var e = entries[t.entryIndex];
            if (e.mode == SpawnMode.Infinite && e.enemyPrefab != null)
                s.respawnTimer = e.respawnDelay;
            break;
        }
    }

    private void OnDrawGizmos()
    {
        if (entries == null) return;
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (e == null || e.enemyPrefab == null) continue;

            Color c = e.mode switch
            {
                SpawnMode.Once => new Color(0.4f, 0.8f, 1f, 0.6f),
                SpawnMode.Finite => new Color(1f, 0.85f, 0.2f, 0.6f),
                _ => new Color(1f, 0.3f, 0.3f, 0.6f),
            };
            Gizmos.color = c;

            Vector3 pos = transform.position;
            if (e.scatterRadius > 0f)
            {
                Gizmos.color = new Color(c.r, c.g, c.b, c.a * 0.4f);
                Gizmos.DrawWireSphere(pos, e.scatterRadius);
                Gizmos.color = c;
            }
            Gizmos.DrawWireCube(pos + Vector3.up * 0.1f, Vector3.one * 0.4f);
        }
    }
}
