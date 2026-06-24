using UnityEngine;
using TowerDefense.Nodes;
using TowerDefense.Agents;
using System.Collections.Generic;
using System.Linq;

namespace TowerDefense.Enemies
{
    public class SummonerAttachedNode : MonoBehaviour
    {
        [Header("Summon Settings")]
        [SerializeField] private GameObject enemyPrefab;
        [SerializeField] private float summonInterval = 5f;
        [SerializeField] private int maxSummoned = 3;
        [SerializeField] private Vector3 nodeOffset = Vector3.up * 2f;

        [Header("Spawn Pattern")]
        [SerializeField] private SpawnPattern spawnPattern = SpawnPattern.Single;
        [SerializeField] private int spawnCount = 3;
        [SerializeField] private float spawnRadius = 2f;
        [SerializeField] private bool faceOutward = true;

        [Header("Pool Settings")]
        [SerializeField] private bool usePooling = true;
        [SerializeField] private int poolSize = 10;

        private enum SpawnPattern
        {
            Single,
            Circle,
            Line
        }

        private Agent summonerAgent;
        private GameObject attachedNodeObject;
        private Node attachedNode;
        private float summonTimer;
        private int currentSummonedCount;
        private Node cachedNextPathNode;

        // Pool system
        private Queue<GameObject> enemyPool;
        private List<GameObject> activeEnemies = new List<GameObject>();

        public Node AttachedNode => attachedNode;
        public int CurrentSummonedCount => currentSummonedCount;
        public int MaxSummoned => maxSummoned;

        private void Awake()
        {
            summonerAgent = GetComponent<Agent>();
            if (summonerAgent == null)
            {
                Debug.LogError("SummonerAttachedNode requires an Agent component!");
                enabled = false;
                return;
            }

            if (usePooling)
            {
                InitializePool();
            }
        }

        private void Start()
        {
            CreateAttachedNode();
            summonTimer = summonInterval;
        }

        private void Update()
        {
            if (attachedNodeObject != null && summonerAgent != null)
            {
                attachedNodeObject.transform.position = transform.position + nodeOffset;
                UpdateNodePathConnection();
            }

            // Проверяем что есть следующий узел перед спавном
            if (currentSummonedCount < maxSummoned && enemyPrefab != null && cachedNextPathNode != null)
            {
                summonTimer -= Time.deltaTime;
                if (summonTimer <= 0)
                {
                    SummonEnemies();
                    summonTimer = summonInterval;
                }
            }
        }

        private void InitializePool()
        {
            enemyPool = new Queue<GameObject>();
            for (int i = 0; i < poolSize; i++)
            {
                GameObject enemy = Instantiate(enemyPrefab);
                enemy.SetActive(false);
                enemyPool.Enqueue(enemy);

                var agent = enemy.GetComponent<Agent>();
                if (agent != null)
                {
                    agent.removed += (damageable) => OnEnemyDeath(enemy);
                }
            }
        }

        private GameObject GetPooledEnemy()
        {
            if (!usePooling) return Instantiate(enemyPrefab);

            GameObject enemy;
            if (enemyPool.Count > 0)
            {
                enemy = enemyPool.Dequeue();
                enemy.SetActive(true);
            }
            else
            {
                enemy = Instantiate(enemyPrefab);
                var agent = enemy.GetComponent<Agent>();
                if (agent != null)
                {
                    agent.removed += (damageable) => OnEnemyDeath(enemy);
                }
            }

            return enemy;
        }

        public void ReturnToPool(GameObject enemy)
        {
            if (!usePooling || enemy == null) return;

            // Отписываемся от события смерти при возврате в пул
            var agent = enemy.GetComponent<Agent>();
            if (agent != null)
            {
                agent.removed -= (damageable) => OnEnemyDeath(enemy);
            }

            enemy.SetActive(false);
            enemyPool.Enqueue(enemy);
        }

        private void OnEnemyDeath(GameObject enemy)
        {
            if (activeEnemies.Contains(enemy))
            {
                activeEnemies.Remove(enemy);
                currentSummonedCount = Mathf.Max(0, currentSummonedCount - 1);

                if (usePooling)
                {
                    ReturnToPool(enemy);
                }
            }
        }

        private void CreateAttachedNode()
        {
            attachedNodeObject = new GameObject($"SummonNode_{gameObject.name}");
            attachedNodeObject.transform.position = transform.position + nodeOffset;

            var collider = attachedNodeObject.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = 1f;
            collider.enabled = false;

            attachedNode = attachedNodeObject.AddComponent<Node>();
            attachedNodeObject.transform.SetParent(transform);
        }

        private void UpdateNodePathConnection()
        {
            if (attachedNode == null || summonerAgent == null) return;

            Node nextNode = GetSummonerNextNode();

            if (cachedNextPathNode != nextNode)
            {
                cachedNextPathNode = nextNode;

                if (cachedNextPathNode != null)
                {
                    // Настраиваем селектор узла
                    var selector = attachedNode.GetComponent<FixedNodeSelector>();
                    if (selector == null)
                    {
                        selector = attachedNode.gameObject.AddComponent<FixedNodeSelector>();
                    }

                    // Используем рефлексию для установки linkedNodes
                    var field = typeof(FixedNodeSelector).GetField("linkedNodes",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    if (field != null)
                    {
                        var linkedNodes = field.GetValue(selector) as List<Node>;
                        if (linkedNodes == null)
                        {
                            linkedNodes = new List<Node>();
                            field.SetValue(selector, linkedNodes);
                        }
                        linkedNodes.Clear();
                        linkedNodes.Add(cachedNextPathNode);
                    }

                    Debug.Log($"[Summoner] Attached node connected to: {cachedNextPathNode.name}");
                }
            }
        }

        private void SummonEnemies()
        {
            if (enemyPrefab == null || attachedNode == null || cachedNextPathNode == null) return;
            if (currentSummonedCount >= maxSummoned) return;

            switch (spawnPattern)
            {
                case SpawnPattern.Single:
                    SummonSingle();
                    break;
                case SpawnPattern.Circle:
                    SummonCircle();
                    break;
                case SpawnPattern.Line:
                    SummonLine();
                    break;
            }
        }

        private void SummonSingle()
        {
            if (currentSummonedCount >= maxSummoned) return;
            SpawnEnemyAtPosition(attachedNode.transform.position);
        }

        private void SummonCircle()
        {
            int enemiesToSpawn = Mathf.Min(spawnCount, maxSummoned - currentSummonedCount);

            if (enemiesToSpawn <= 0) return;

            Debug.Log($"[Summoner] Spawning {enemiesToSpawn} enemies in circle pattern (radius: {spawnRadius})");

            for (int i = 0; i < enemiesToSpawn; i++)
            {
                // Исправлено: правильное вычисление угла в радианах
                float angle = (360f * i / enemiesToSpawn) * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * spawnRadius;
                Vector3 spawnPos = attachedNode.transform.position + offset;

                SpawnEnemyAtPosition(spawnPos, i);
            }
        }

        private void SummonLine()
        {
            int enemiesToSpawn = Mathf.Min(spawnCount, maxSummoned - currentSummonedCount);

            if (enemiesToSpawn <= 0) return;

            Debug.Log($"[Summoner] Spawning {enemiesToSpawn} enemies in line pattern (spacing: {spawnRadius})");

            Vector3 startPos = attachedNode.transform.position - Vector3.right * (spawnRadius * (enemiesToSpawn - 1) / 2f);

            for (int i = 0; i < enemiesToSpawn; i++)
            {
                Vector3 offset = Vector3.right * (spawnRadius * i);
                SpawnEnemyAtPosition(startPos + offset, i);
            }
        }

        private void SpawnEnemyAtPosition(Vector3 spawnPos, int index = 0)
        {
            GameObject enemy = GetPooledEnemy();

            // УСТАНАВЛИВАЕМ ПОЗИЦИЮ ДО ТОГО, КАК ПОЛУЧАЕМ КОМПОНЕНТЫ
            enemy.transform.position = spawnPos;

            // Устанавливаем поворот врага
            if (faceOutward && spawnPattern == SpawnPattern.Circle)
            {
                Vector3 direction = (spawnPos - attachedNode.transform.position).normalized;
                if (direction != Vector3.zero)
                {
                    enemy.transform.rotation = Quaternion.LookRotation(direction);
                }
                else
                {
                    enemy.transform.rotation = Quaternion.identity;
                }
            }
            else
            {
                enemy.transform.rotation = Quaternion.identity;
            }

            Agent enemyAgent = enemy.GetComponent<Agent>();
            if (enemyAgent != null)
            {
                // Устанавливаем узлы (НЕ ПЕРЕЗАПИСЫВАЕМ ПОЗИЦИЮ!)
                SetEnemyNodes(enemyAgent);

                currentSummonedCount++;
                activeEnemies.Add(enemy);

                Debug.Log($"[Summoner] Spawned {enemy.name} at position {spawnPos} (distance from center: {Vector3.Distance(spawnPos, attachedNode.transform.position):F2}) targeting node {cachedNextPathNode.name}. Total active: {currentSummonedCount}/{maxSummoned}");
            }
            else
            {
                Debug.LogError($"Summoned enemy has no Agent component!");
                if (usePooling)
                {
                    ReturnToPool(enemy);
                }
                else
                {
                    Destroy(enemy);
                }
            }
        }

        private void SetEnemyNodes(Agent enemyAgent)
        {
            if (enemyAgent == null || attachedNode == null || cachedNextPathNode == null) return;

            // Получаем все нужные поля через рефлексию
            var currentNodeField = typeof(Agent).GetField("m_CurrentNode",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var targetNodeField = typeof(Agent).GetField("m_TargetNode",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var targetPositionField = typeof(Agent).GetField("m_TargetPosition",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var isMovingField = typeof(Agent).GetField("m_IsMoving",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            // Устанавливаем текущий узел
            if (currentNodeField != null)
            {
                currentNodeField.SetValue(enemyAgent, attachedNode);
            }

            // Устанавливаем целевой узел
            if (targetNodeField != null)
            {
                targetNodeField.SetValue(enemyAgent, cachedNextPathNode);
            }

            // Устанавливаем целевую позицию
            if (targetPositionField != null)
            {
                Vector3 targetPos = cachedNextPathNode.transform.position;
                targetPositionField.SetValue(enemyAgent, targetPos);
            }

            // Включаем движение
            if (isMovingField != null)
            {
                isMovingField.SetValue(enemyAgent, true);
            }

            // УБИРАЕМ ЭТУ СТРОКУ - она перезаписывает позицию врага!
            // enemyAgent.transform.position = attachedNode.transform.position;
        }

        private Node GetSummonerNextNode()
        {
            if (summonerAgent == null) return null;

            var currentNodeField = typeof(Agent).GetField("m_CurrentNode",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

            if (currentNodeField != null)
            {
                var currentNode = currentNodeField.GetValue(summonerAgent) as Node;
                if (currentNode != null)
                {
                    Node nextNode = currentNode.GetNextNode();
                    return nextNode;
                }
            }

            return null;
        }

        public void ForceSummon()
        {
            if (currentSummonedCount < maxSummoned && cachedNextPathNode != null)
            {
                SummonEnemies();
                summonTimer = summonInterval;
            }
        }

        public void ClearAllSummonedEnemies()
        {
            foreach (var enemy in activeEnemies.ToList())
            {
                if (enemy != null)
                {
                    if (usePooling)
                    {
                        ReturnToPool(enemy);
                    }
                    else
                    {
                        Destroy(enemy);
                    }
                }
            }
            activeEnemies.Clear();
            currentSummonedCount = 0;
        }

        private void OnDestroy()
        {
            ClearAllSummonedEnemies();

            if (enemyPool != null)
            {
                foreach (var enemy in enemyPool)
                {
                    if (enemy != null) Destroy(enemy);
                }
                enemyPool.Clear();
            }

            if (attachedNodeObject != null)
            {
                Destroy(attachedNodeObject);
            }
        }

        private void OnDrawGizmos()
        {
            if (!Application.isPlaying && !enabled) return;

            // Рисуем узел призыва
            if (attachedNode != null)
            {
                Gizmos.color = Color.magenta;
                Gizmos.DrawWireSphere(attachedNode.transform.position, 1f);
                Gizmos.DrawLine(transform.position, attachedNode.transform.position);

                // Рисуем паттерн спавна
                DrawSpawnPatternGizmos();
            }
            else if (enabled)
            {
                Gizmos.color = new Color(1f, 0f, 1f, 0.5f);
                Vector3 previewPos = transform.position + nodeOffset;
                Gizmos.DrawWireSphere(previewPos, 1f);
                Gizmos.DrawLine(transform.position, previewPos);

                // Рисуем превью паттерна спавна
                DrawSpawnPatternGizmosPreview(previewPos);
            }

            // Рисуем связь с следующим узлом
            if (cachedNextPathNode != null && attachedNode != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawLine(attachedNode.transform.position, cachedNextPathNode.transform.position);
            }
        }

        private void DrawSpawnPatternGizmos()
        {
            if (attachedNode == null) return;

            Vector3 center = attachedNode.transform.position;

            switch (spawnPattern)
            {
                case SpawnPattern.Circle:
                    Gizmos.color = new Color(1f, 0.5f, 0f, 0.3f);
                    DrawCircleGizmos(center, spawnRadius);

                    // Показываем позиции спавна
                    Gizmos.color = Color.yellow;
                    for (int i = 0; i < spawnCount; i++)
                    {
                        float angle = (360f * i / spawnCount) * Mathf.Deg2Rad;
                        Vector3 offset = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * spawnRadius;
                        Gizmos.DrawWireSphere(center + offset, 0.3f);
                    }
                    break;

                case SpawnPattern.Line:
                    Gizmos.color = Color.yellow;
                    Vector3 startPos = center - Vector3.right * (spawnRadius * (spawnCount - 1) / 2f);
                    for (int i = 0; i < spawnCount; i++)
                    {
                        Vector3 offset = Vector3.right * (spawnRadius * i);
                        Gizmos.DrawWireSphere(startPos + offset, 0.3f);
                    }
                    break;

                case SpawnPattern.Single:
                    Gizmos.color = Color.yellow;
                    Gizmos.DrawWireSphere(center, 0.5f);
                    break;
            }
        }

        private void DrawSpawnPatternGizmosPreview(Vector3 center)
        {
            switch (spawnPattern)
            {
                case SpawnPattern.Circle:
                    Gizmos.color = new Color(1f, 0.5f, 0f, 0.3f);
                    DrawCircleGizmos(center, spawnRadius);

                    Gizmos.color = Color.yellow;
                    for (int i = 0; i < spawnCount; i++)
                    {
                        float angle = (360f * i / spawnCount) * Mathf.Deg2Rad;
                        Vector3 offset = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * spawnRadius;
                        Gizmos.DrawWireSphere(center + offset, 0.3f);
                    }
                    break;

                case SpawnPattern.Line:
                    Gizmos.color = Color.yellow;
                    Vector3 startPos = center - Vector3.right * (spawnRadius * (spawnCount - 1) / 2f);
                    for (int i = 0; i < spawnCount; i++)
                    {
                        Vector3 offset = Vector3.right * (spawnRadius * i);
                        Gizmos.DrawWireSphere(startPos + offset, 0.3f);
                    }
                    break;

                case SpawnPattern.Single:
                    Gizmos.color = Color.yellow;
                    Gizmos.DrawWireSphere(center, 0.5f);
                    break;
            }
        }

        private void DrawCircleGizmos(Vector3 center, float radius)
        {
            int segments = 32;
            float angleStep = 360f / segments * Mathf.Deg2Rad;

            Vector3 prevPoint = center + new Vector3(Mathf.Sin(0), 0, Mathf.Cos(0)) * radius;

            for (int i = 1; i <= segments; i++)
            {
                float angle = angleStep * i;
                Vector3 newPoint = center + new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * radius;
                Gizmos.DrawLine(prevPoint, newPoint);
                prevPoint = newPoint;
            }
        }
    }
}