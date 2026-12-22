using UnityEngine;

namespace YanyunSJTU.Runtime
{
    /// <summary>
    /// 敌人头顶血条、名字、状态与红光卸势(弹反)预警 HUD。
    /// 解决玩家不知道怪物状态、不知道怎么打/何时弹反的引导痛点。
    /// </summary>
    public class EnemyHealthBarUI : MonoBehaviour
    {
        [SerializeField] private string displayName = "敌对单位";
        [SerializeField] private float heightOffset = 2.4f;
        [SerializeField] private float maxVisibleDistance = 32f;

        private CombatActor combat;
        private BlackSwanAI swanAi;
        private PuppetAI puppetAi;
        private BossMicroCalcAI bossAi;

        public void Configure(string nameLabel, float yOffset = 2.4f)
        {
            displayName = nameLabel;
            heightOffset = yOffset;
        }

        private void Awake()
        {
            combat = GetComponent<CombatActor>();
            swanAi = GetComponent<BlackSwanAI>();
            puppetAi = GetComponent<PuppetAI>();
            bossAi = GetComponent<BossMicroCalcAI>();
        }

        private void OnGUI()
        {
            if (combat == null || combat.IsDead || Camera.main == null) return;

            Vector3 worldPos = transform.position + Vector3.up * heightOffset;
            float dist = Vector3.Distance(Camera.main.transform.position, worldPos);
            if (dist > maxVisibleDistance) return;

            Vector3 screenPos = Camera.main.WorldToScreenPoint(worldPos);
            if (screenPos.z <= 0f) return;

            string statusTag = GetStatusTag(out bool isWarning, out bool isPeaceful);
            float barW = 148f;
            float x = screenPos.x - barW * 0.5f;
            float y = Screen.height - screenPos.y - 34f;

            // 名字与状态
            GUIStyle labelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 12,
                fontStyle = FontStyle.Bold
            };
            labelStyle.normal.textColor = isWarning
                ? new Color(1f, 0.3f, 0.25f)
                : (isPeaceful ? new Color(0.45f, 0.95f, 0.6f) : new Color(0.98f, 0.92f, 0.78f));

            GUI.Label(new Rect(x - 40f, y - 20f, barW + 80f, 20f), $"{displayName}  [{statusTag}]", labelStyle);

            // 血条背景与填充
            float ratio = combat.MaxHp > 0f ? Mathf.Clamp01(combat.CurrentHp / combat.MaxHp) : 0f;
            Color prev = GUI.color;
            GUI.color = new Color(0.08f, 0.08f, 0.1f, 0.85f);
            GUI.DrawTexture(new Rect(x, y, barW, 10f), Texture2D.whiteTexture);

            GUI.color = isPeaceful ? new Color(0.28f, 0.78f, 0.45f) : new Color(0.84f, 0.22f, 0.20f);
            GUI.DrawTexture(new Rect(x + 1f, y + 1f, (barW - 2f) * ratio, 8f), Texture2D.whiteTexture);
            GUI.color = prev;

            if (isWarning)
            {
                GUIStyle warnStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 13,
                    fontStyle = FontStyle.Bold
                };
                warnStyle.normal.textColor = new Color(1f, 0.85f, 0.2f);
                GUI.Label(new Rect(x - 50f, y - 40f, barW + 100f, 20f), "【红光预警：按 Q 卸势弹反！】", warnStyle);
            }
        }

        private string GetStatusTag(out bool isWarning, out bool isPeaceful)
        {
            isWarning = false;
            isPeaceful = false;
            if (swanAi != null)
            {
                if (swanAi.State == BlackSwanState.Eat) { isPeaceful = true; return "和平吃糕"; }
                if (swanAi.State == BlackSwanState.Alert || swanAi.State == BlackSwanState.Charge) { isWarning = true; return "冲锋预警!"; }
                return "巡逻中";
            }
            if (puppetAi != null)
            {
                if (puppetAi.State == PuppetState.Sleep) { isPeaceful = true; return "口令休眠"; }
                if (puppetAi.State == PuppetState.Melee) { isWarning = true; return "挥戟攻击!"; }
                if (puppetAi.State == PuppetState.Chase) return "追击中";
                return "巡逻中";
            }
            if (bossAi != null)
            {
                if (bossAi.State == BossState.Stagger) { isPeaceful = true; return "气竭硬直!快输出"; }
                if (bossAi.State == BossState.Phase2) { isWarning = true; return "二阶段·矩阵剑阵"; }
                if (bossAi.State == BossState.Phase1) return "一阶段·剑气问道";
                return "镇守天台";
            }
            return "警戒";
        }
    }
}
