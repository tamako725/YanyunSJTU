using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace YanyunSJTU.Runtime
{
    [Serializable]
    public class GameSaveData
    {
        public int version = 1;
        public string savedAtUtc;
        public Vector3 playerPosition;
        public float playerYaw;
        public float playerHp;
        public string activeMainQuestId;
        public bool isSealBroken;
        public bool isBossDefeated;
        public bool isBellRung;
        public List<string> completedQuests = new List<string>();
        public List<string> inventoryItems = new List<string>();
        public List<string> collectedOddities = new List<string>();
    }

    /// <summary>
    /// 本地 JSON 存档与读档系统（Application.persistentDataPath/yanyun_sjtu_save.json）。
    /// 支持界碑自动存档、F5 手动存档、F9 快捷读档，以及原子写入防存档损坏。
    /// </summary>
    public class SaveSystem : MonoBehaviour
    {
        public static SaveSystem Instance { get; private set; }

        private const string DefaultFileName = "yanyun_sjtu_save.json";
        private string customSavePathOverride;

        public string SaveFilePath => string.IsNullOrEmpty(customSavePathOverride)
            ? Path.Combine(Application.persistentDataPath, DefaultFileName)
            : customSavePathOverride;

        public bool HasSaveFile => File.Exists(SaveFilePath);
        public string LastStatusNote { get; private set; } = string.Empty;

        public void SetSavePathOverride(string path) => customSavePathOverride = path;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnEnable()
        {
            EventBus.Subscribe<POIInteractedEvent>(OnPoiInteractedAutoSave);
            EventBus.Subscribe<SealBrokenEvent>(OnSealBrokenAutoSave);
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<POIInteractedEvent>(OnPoiInteractedAutoSave);
            EventBus.Unsubscribe<SealBrokenEvent>(OnSealBrokenAutoSave);
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (Application.isBatchMode) return;
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.f5Key.wasPressedThisFrame)
            {
                if (SaveGame())
                {
                    QuestSystem.Instance?.ShowExternalToast("【存档成功】已写入本地江湖行囊（F9 可随时读档）。");
                }
            }
            else if (kb.f9Key.wasPressedThisFrame)
            {
                if (LoadGame())
                {
                    QuestSystem.Instance?.ShowExternalToast("【读档成功】已恢复至上次存档进度。");
                }
                else
                {
                    QuestSystem.Instance?.ShowExternalToast("【读档提示】尚未找到本地存档，请先按 F5 存档或点亮界碑。");
                }
            }
        }

        private void OnPoiInteractedAutoSave(POIInteractedEvent evt)
        {
            if (evt.PoiId == "Boundary_Nanyang" || evt.PoiId == "Scroll_01_Lake" || evt.PoiId == "Scroll_02_Eaves")
            {
                SaveGame();
            }
        }

        private void OnSealBrokenAutoSave(SealBrokenEvent evt)
        {
            SaveGame();
        }

        public bool SaveGame()
        {
            try
            {
                GameSaveData data = new GameSaveData
                {
                    version = 1,
                    savedAtUtc = DateTime.UtcNow.ToString("o")
                };

                PlayerHFSM player = FindFirstObjectByType<PlayerHFSM>();
                if (player != null)
                {
                    data.playerPosition = player.transform.position;
                    data.playerYaw = player.transform.eulerAngles.y;
                    CombatActor combat = player.GetComponent<CombatActor>();
                    data.playerHp = combat != null ? combat.CurrentHp : 100f;
                }

                QuestSystem quests = QuestSystem.Instance != null ? QuestSystem.Instance : FindFirstObjectByType<QuestSystem>();
                if (quests != null)
                {
                    quests.ExportSaveState(data);
                }

                string dir = Path.GetDirectoryName(SaveFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonUtility.ToJson(data, prettyPrint: true);
                string tmpPath = SaveFilePath + ".tmp";
                File.WriteAllText(tmpPath, json);
                if (File.Exists(SaveFilePath)) File.Delete(SaveFilePath);
                File.Move(tmpPath, SaveFilePath);

                LastStatusNote = $"Saved at {data.savedAtUtc}";
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] SaveGame failed: {ex.Message}");
                return false;
            }
        }

        public bool LoadGame()
        {
            if (!File.Exists(SaveFilePath)) return false;

            try
            {
                string json = File.ReadAllText(SaveFilePath);
                GameSaveData data = JsonUtility.FromJson<GameSaveData>(json);
                if (data == null) return false;

                PlayerHFSM player = FindFirstObjectByType<PlayerHFSM>();
                if (player != null && data.playerPosition.sqrMagnitude > 0.01f)
                {
                    player.TeleportTo(data.playerPosition);
                    player.transform.rotation = Quaternion.Euler(0f, data.playerYaw, 0f);
                    CombatActor combat = player.GetComponent<CombatActor>();
                    if (combat != null && data.playerHp > 0f)
                    {
                        combat.SetCurrentHp(data.playerHp);
                    }
                }

                QuestSystem quests = QuestSystem.Instance != null ? QuestSystem.Instance : FindFirstObjectByType<QuestSystem>();
                if (quests != null)
                {
                    quests.ImportSaveState(data);
                }

                LastStatusNote = $"Loaded save from {data.savedAtUtc}";
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] LoadGame failed: {ex.Message}");
                return false;
            }
        }

        public void DeleteSave()
        {
            if (File.Exists(SaveFilePath))
            {
                File.Delete(SaveFilePath);
            }
        }
    }
}
