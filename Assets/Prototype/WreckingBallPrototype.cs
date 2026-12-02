using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WreckingBall.Prototype
{
    [DisallowMultipleComponent]
    public sealed class WreckingBallPrototype : MonoBehaviour
    {
        private enum PROTOTYPE_SCREEN { WORKSHOP, SORTIE, RESULT }

        private const float STEP = 1f / 100f;
        private static readonly Color PANEL = new(0.055f, 0.073f, 0.092f, 0.96f);
        private static readonly Color CARD = PrototypeArenaView.ColorFor(0x202c37);
        private static readonly Color HOVER = PrototypeArenaView.ColorFor(0x344757);
        private static readonly Color MUTED = PrototypeArenaView.ColorFor(0xa9bbc8);
        private static readonly Color AMBER = PrototypeArenaView.ColorFor(0xffbd6e);
        private static readonly Color CYAN = PrototypeArenaView.ColorFor(0x74e4dc);
        private static readonly Color GREEN = PrototypeArenaView.ColorFor(0xb6ea77);
        private static readonly Color RED = PrototypeArenaView.ColorFor(0xff7771);
        private static readonly Color VIOLET = PrototypeArenaView.ColorFor(0xd2aeff);

        private static readonly string[] WORKSHOP_SECTIONS = { "구동", "철구", "회수", "생존" };
        private static readonly string[] UPGRADE_NAMES =
        {
            "기본 가속력", "조향 반응", "부스트 회복 속도",
            "직접 타격 피해", "충돌 후 속도 유지", "넉백 강도",
            "고철 흡입 반경", "고철 흡입 속도", "연쇄 처치 보너스 고철",
            "최대 체력", "받는 피해 감소", "수리 부품 회복량"
        };

        [SerializeField] private PrototypeVisualAssets _visualAssets;
        [SerializeField] private Font _koreanFont;

        private readonly PrototypeArenaSimulation SIMULATION = new();
        private readonly List<(Rect Bounds, Action Click)> BUTTONS = new();
        private PrototypeArenaView _arenaView;
        private PrototypeWorkshop _workshop;
        private PROTOTYPE_SCREEN _screen;
        private WORKSHOP_STAT _selectedStat;
        private GUIStyle _textStyle;
        private Vector2 _pointer;
        private float _remainder;
        private int _sortieId;
        private int _payout;
        private bool _paused;
        private bool _firstBossAward;

        private void Awake()
        {
            if (_visualAssets == null || !_visualAssets.Ready)
            {
                Debug.LogError("폐공장 프로토타입 씬에 머티리얼 또는 메시가 연결되지 않았습니다.", this);
                return;
            }

            _workshop = new PrototypeWorkshop();
            _arenaView = new PrototypeArenaView(transform, _visualAssets);
            SIMULATION.Hit += _arenaView.ShowHit;
            SIMULATION.Shockwave += _arenaView.ShowShockwave;
            SIMULATION.Destroyed += _arenaView.ShowDestruction;
            SIMULATION.Collected += _arenaView.PlayPickup;
            SIMULATION.PlayerHit += _arenaView.ShowPlayerHit;
            SIMULATION.BossKilled += OnBossKilled;
            SIMULATION.Reset(default);
            _arenaView.Draw(SIMULATION, 0f);
        }

        private void OnDestroy()
        {
            if (_arenaView != null)
            {
                _arenaView.Dispose();
            }
        }

        private void Update()
        {
            if (_arenaView == null)
            {
                return;
            }

            if (HandleClick())
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (_screen != PROTOTYPE_SCREEN.SORTIE)
            {
                if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                {
                    if (_screen == PROTOTYPE_SCREEN.WORKSHOP)
                    {
                        Deploy();
                    }
                    else
                    {
                        ReturnToWorkshop();
                    }
                }
                return;
            }

            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                _paused = !_paused;
                _remainder = 0f;
            }
            if (_paused)
            {
                return;
            }

            if (keyboard != null && keyboard.eKey.wasPressedThisFrame)
            {
                SIMULATION.CallExit();
            }

            Vector2 input = Vector2.zero;
            bool boost = false;
            bool brake = false;
            if (keyboard != null)
            {
                float horizontal = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
                float vertical = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
                input = new Vector2(horizontal, vertical);
                boost = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                brake = keyboard.spaceKey.isPressed;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.08f);
            _remainder += dt;
            while (_remainder >= STEP && SIMULATION.State == RUN_STATE.PLAYING)
            {
                SIMULATION.Tick(input, boost, brake, STEP);
                _remainder -= STEP;
            }
            _arenaView.Draw(SIMULATION, dt);
            if (SIMULATION.State != RUN_STATE.PLAYING)
            {
                CompleteSortie();
            }
        }

        private void Deploy()
        {
            _sortieId = _workshop.BeginSortie(out PrototypeRunUpgrades equipment);
            _firstBossAward = false;
            _paused = false;
            _remainder = 0f;
            _screen = PROTOTYPE_SCREEN.SORTIE;
            BUTTONS.Clear();
            SIMULATION.Reset(equipment);
            _arenaView.Reset();
            _arenaView.Draw(SIMULATION, 0f);
        }

        private void CompleteSortie()
        {
            _payout = _workshop.Settle(_sortieId, SIMULATION.CollectedScrap, SIMULATION.State == RUN_STATE.EXTRACTED);
            _screen = PROTOTYPE_SCREEN.RESULT;
            _paused = false;
            BUTTONS.Clear();
        }

        private void ReturnToWorkshop()
        {
            _screen = PROTOTYPE_SCREEN.WORKSHOP;
            BUTTONS.Clear();
        }

        private void OnBossKilled()
        {
            _firstBossAward = _workshop.AwardFirstBoss();
        }

        private bool HandleClick()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
            {
                return false;
            }

            Vector2 pointer = GetPointer(mouse, UiScale());
            for (int index = BUTTONS.Count - 1; index >= 0; index--)
            {
                var button = BUTTONS[index];
                if (button.Bounds.Contains(pointer))
                {
                    button.Click();
                    return true;
                }
            }
            return false;
        }

        private void OnGUI()
        {
            if (_arenaView == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            _textStyle ??= new GUIStyle(GUI.skin.label) { font = _koreanFont };
            float scale = UiScale();
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            _pointer = GetPointer(Mouse.current, scale);
            BUTTONS.Clear();

            if (_screen == PROTOTYPE_SCREEN.WORKSHOP)
            {
                DrawWorkshop(width, height);
            }
            else
            {
                DrawSortie(width, height);
                if (_screen == PROTOTYPE_SCREEN.RESULT)
                {
                    DrawResult(width, height);
                }
                else if (_paused)
                {
                    DrawPause(width, height);
                }
            }

            GUI.matrix = previous;
        }

        private void DrawWorkshop(float width, float height)
        {
            Dim(width, height);
            Rect panel = Centered(width, height, 1192f, 686f);
            float x = panel.x + 26f;
            float y = panel.y + 22f;
            Fill(panel, PANEL);
            Fill(new Rect(panel.x, panel.y, panel.width, 3f), AMBER);
            Label(new Rect(x, y, 650f, 43f), "폐공장 정비소", 30, Color.white, bold: true);
            Label(new Rect(x, y + 49f, 650f, 24f), "개조 효과는 다음 출격부터 적용됩니다.", 15, MUTED);
            Label(new Rect(panel.xMax - 450f, y + 2f, 424f, 32f), $"보유 고철 {_workshop.Bank}개    특수 모듈 {_workshop.Modules}개", 22, GREEN, TextAnchor.MiddleRight, true);
            Label(new Rect(panel.xMax - 450f, y + 44f, 424f, 24f), _workshop.BossDefeated ? "폐공장 보스 처치 완료" : "보스를 처음 처치하면 특수 모듈 1개를 얻습니다.", 13, AMBER, TextAnchor.MiddleRight, true);

            for (int group = 0; group < WORKSHOP_SECTIONS.Length; group++)
            {
                float groupX = x + group * 291f;
                Label(new Rect(groupX, y + 93f, 266f, 25f), WORKSHOP_SECTIONS[group], 13, AMBER, bold: true);
                for (int row = 0; row < 3; row++)
                {
                    WORKSHOP_STAT stat = (WORKSHOP_STAT)(group * 3 + row);
                    DrawWorkshopStat(new Rect(groupX, y + 122f + row * 60f, 266f, 54f), stat);
                }
            }

            DrawPurchase(x, y + 312f);
            DrawSkillCards(x, y + 455f);
            Label(new Rect(x, panel.yMax - 54f, 720f, 33f), "출구 개방 가능 02:00    정예 출현 04:00    보스 출현 07:00", 14, MUTED, bold: true);
            Button(new Rect(panel.xMax - 282f, panel.yMax - 61f, 256f, 42f), "출격  [Enter]", GREEN, Deploy);
        }

        private void DrawWorkshopStat(Rect bounds, WORKSHOP_STAT stat)
        {
            int rank = _workshop.Rank(stat);
            Color accent = stat == _selectedStat ? AMBER : MUTED;
            RegisterButton(bounds, () => _selectedStat = stat);
            Fill(bounds, bounds.Contains(_pointer) || stat == _selectedStat ? HOVER : CARD);
            if (stat == _selectedStat)
            {
                Fill(new Rect(bounds.x, bounds.y, 3f, bounds.height), AMBER);
            }
            Label(new Rect(bounds.x + 10f, bounds.y + 2f, 195f, 24f), UPGRADE_NAMES[(int)stat], 14, Color.white, bold: true);
            Label(new Rect(bounds.x + 10f, bounds.y + 28f, 177f, 19f), Effect(stat, rank), 12, accent);
            Label(new Rect(bounds.xMax - 58f, bounds.y + 28f, 47f, 19f), $"{rank}/{PrototypeWorkshop.RANK_LIMIT}", 12, accent, TextAnchor.MiddleRight, true);
        }

        private void DrawPurchase(float x, float y)
        {
            Rect panel = new(x, y, 1140f, 123f);
            Fill(panel, CARD);
            WORKSHOP_STAT stat = _selectedStat;
            int rank = _workshop.Rank(stat);
            Label(new Rect(x + 14f, y + 7f, 560f, 28f), UPGRADE_NAMES[(int)stat], 18, Color.white, bold: true);
            PurchaseQuote next = _workshop.Quote(stat, PURCHASE_MODE.ONE);
            string detail = next.LEVELS == 0
                ? $"{Effect(stat, rank)}  ·  최대 단계"
                : $"{Effect(stat, rank)} → {Effect(stat, rank + next.LEVELS)}  ·  5단계 효과 {Effect(stat, PrototypeWorkshop.RANK_LIMIT)}";
            Label(new Rect(x + 14f, y + 35f, 720f, 23f), detail, 14, MUTED);
            DrawPurchaseButton(new Rect(x + 14f, y + 72f, 253f, 35f), "다음 단계", stat, PURCHASE_MODE.ONE);
            DrawPurchaseButton(new Rect(x + 278f, y + 72f, 253f, 35f), "5단계까지", stat, PURCHASE_MODE.MILESTONE);
            DrawPurchaseButton(new Rect(x + 542f, y + 72f, 253f, 35f), "최대 구매", stat, PURCHASE_MODE.MAXIMUM);
            Button(new Rect(x + 822f, y + 72f, 302f, 35f), $"환불  ·  고철 {_workshop.Invested(stat)}개", RED, () => _workshop.Refund(stat), rank > 0);
        }

        private void DrawPurchaseButton(Rect bounds, string name, WORKSHOP_STAT stat, PURCHASE_MODE mode)
        {
            PurchaseQuote quote = _workshop.Quote(stat, mode);
            string label = quote.LEVELS == 0 ? name : $"{name}  +{quote.LEVELS}단계  ·  고철 {quote.COST}개";
            Button(bounds, label, AMBER, () => _workshop.Buy(stat, mode), quote.LEVELS > 0 && quote.COST <= _workshop.Bank);
        }

        private void DrawSkillCards(float x, float y)
        {
            Label(new Rect(x, y, 1138f, 26f), "특수 스킬  ·  최대 1개 장착", 13, AMBER, bold: true);
            for (int index = 0; index < 3; index++)
            {
                SHIP_SKILL skill = (SHIP_SKILL)(index + 1);
                Rect card = new(x + index * 385f, y + 30f, 370f, 113f);
                bool equipped = _workshop.Equipped == skill;
                Fill(card, CARD);
                Label(new Rect(card.x + 12f, card.y + 7f, 346f, 27f), SkillName(skill), 17, equipped ? GREEN : Color.white, bold: true);
                Label(new Rect(card.x + 12f, card.y + 35f, 346f, 23f), SkillDescription(skill), 13, MUTED);
                Rect button = new(card.x + 12f, card.y + 68f, 346f, 33f);
                if (_workshop.KnowsSkill(skill))
                {
                    Button(button, equipped ? "장착 중  ·  해제" : "장착", equipped ? GREEN : CYAN, () => _workshop.Equip(equipped ? SHIP_SKILL.NONE : skill));
                }
                else
                {
                    Button(button, "해금  ·  특수 모듈 1개", VIOLET, () => _workshop.Unlock(skill), _workshop.Modules > 0);
                }
            }
        }

        private void DrawSortie(float width, float height)
        {
            float middle = width * 0.5f;
            Fill(new Rect(24f, 20f, 259f, 100f), PANEL);
            Label(new Rect(37f, 26f, 93f, 20f), "차량 체력", 13, MUTED, bold: true);
            Label(new Rect(146f, 26f, 122f, 20f), $"{Mathf.CeilToInt(SIMULATION.Health)} / {Mathf.RoundToInt(SIMULATION.MaxHealth)}", 13, Color.white, TextAnchor.MiddleRight, true);
            float hull = SIMULATION.Health / SIMULATION.MaxHealth;
            Meter(new Rect(38f, 48f, 230f, 7f), hull, hull < 0.3f ? RED : AMBER);
            Label(new Rect(38f, 60f, 57f, 19f), "부스트", 12, MUTED, bold: true);
            Meter(new Rect(102f, 68f, 166f, 5f), SIMULATION.Boost, CYAN);
            if (SIMULATION.Skill == SHIP_SKILL.CYCLONE_CORE)
            {
                Label(new Rect(38f, 84f, 86f, 19f), "회전 가속", 12, VIOLET, bold: true);
                Meter(new Rect(124f, 92f, 144f, 5f), SIMULATION.CycloneCharge, VIOLET);
            }
            else
            {
                Label(new Rect(38f, 84f, 230f, 19f), SkillName(SIMULATION.Skill), 12, MUTED);
            }

            Fill(new Rect(middle - 135f, 20f, 270f, 94f), PANEL);
            Label(new Rect(middle - 124f, 25f, 248f, 21f), "폐공장 출격", 12, AMBER, TextAnchor.MiddleCenter, true);
            Label(new Rect(middle - 124f, 44f, 248f, 42f), Clock(SIMULATION.Time), 32, Color.white, TextAnchor.MiddleCenter, true);
            string stage = SIMULATION.Time < PrototypeArenaSimulation.ELITE_AT ? $"정예 출현 {Clock(PrototypeArenaSimulation.ELITE_AT)}"
                : SIMULATION.Time < PrototypeArenaSimulation.BOSS_AT && SIMULATION.ElitePresent ? "정예 출현"
                : SIMULATION.Time < PrototypeArenaSimulation.BOSS_AT ? $"보스 출현 {Clock(PrototypeArenaSimulation.BOSS_AT)}"
                : SIMULATION.BossDefeated ? "보스 처치 · 탈출 가능" : "보스 출현";
            Label(new Rect(middle - 124f, 86f, 248f, 20f), stage, 12, MUTED, TextAnchor.MiddleCenter, true);

            float right = width - 307f;
            Fill(new Rect(right, 20f, 283f, 99f), PANEL);
            int scrap = SIMULATION.CollectedScrap;
            Label(new Rect(right + 13f, 28f, 256f, 27f), $"회수 고철  {scrap}개", 19, GREEN, bold: true);
            Label(new Rect(right + 13f, 57f, 256f, 19f), $"탈출 {scrap}개  /  파괴 {PrototypeWorkshop.Payout(scrap, false)}개", 13, MUTED);
            Label(new Rect(right + 13f, 83f, 256f, 22f), ExitStatus(), 14, SIMULATION.ExitOpen ? GREEN : AMBER, bold: true);

            if (SIMULATION.ActiveBoss != null)
            {
                var boss = SIMULATION.ActiveBoss;
                Fill(new Rect(middle - 203f, 125f, 406f, 43f), PANEL);
                Label(new Rect(middle - 193f, 128f, 386f, 18f), "폐공장 파쇄기", 12, RED, TextAnchor.MiddleCenter, true);
                Meter(new Rect(middle - 186f, 151f, 372f, 6f), boss.Health / boss.MaxHealth, RED);
            }

            if (SIMULATION.ChainNotice > 0f)
            {
                Label(new Rect(middle - 120f, 180f, 240f, 34f), $"연쇄 처치 ×{SIMULATION.RecentChain}", 20, AMBER, TextAnchor.MiddleCenter, true);
            }

            Fill(new Rect(middle - 326f, height - 48f, 652f, 28f), PANEL);
            Label(new Rect(middle - 325f, height - 48f, 650f, 28f), "WASD 이동    Shift 부스트    Space 브레이크    E 탈출 호출    Esc 일시 정지", 12, MUTED, TextAnchor.MiddleCenter, true);
        }

        private string ExitStatus()
        {
            if (SIMULATION.ExitOpen)
            {
                return "출구 개방 · 동쪽 문을 통과하세요";
            }
            if (SIMULATION.ExitCalled)
            {
                return $"출구가 {Mathf.CeilToInt(SIMULATION.ExitCountdown)}초 뒤 열립니다";
            }
            if (SIMULATION.Time < PrototypeArenaSimulation.EXTRACTION_AT)
            {
                return $"동쪽 출구 호출까지 {Clock(Mathf.Ceil(SIMULATION.ExitCountdown))}";
            }

            return SIMULATION.NearTerminal ? "E 키로 탈출 호출" : "호출 가능 · 동쪽 단말로 이동";
        }

        private void DrawResult(float width, float height)
        {
            Dim(width, height);
            bool extracted = SIMULATION.State == RUN_STATE.EXTRACTED;
            Rect panel = Centered(width, height, 606f, 377f);
            float x = panel.x + 26f;
            float y = panel.y + 23f;
            Color accent = extracted ? GREEN : RED;
            Fill(panel, PANEL);
            Fill(new Rect(panel.x, panel.y, panel.width, 3f), accent);
            Label(new Rect(x, y, 554f, 40f), extracted ? "탈출 성공" : "차량 파괴", 29, accent, bold: true);
            Label(new Rect(x, y + 52f, 554f, 30f), $"폐공장  {Clock(SIMULATION.Time)}  ·  고철 {SIMULATION.CollectedScrap}개 회수", 15, MUTED);
            Label(new Rect(x, y + 86f, 554f, 43f), $"정비소 지급 고철 +{_payout}개 ({(extracted ? "100%" : "20%")})", 22, Color.white, bold: true);
            Label(new Rect(x, y + 145f, 554f, 26f), $"처치 {SIMULATION.Kills}기    최대 연쇄 {SIMULATION.BestChain}기    최대 단일 피해 {SIMULATION.MaxDirectHit:0}", 15, MUTED);
            Label(new Rect(x, y + 180f, 554f, 25f), $"정예 {(SIMULATION.EliteDefeated ? "처치" : "미처치")}    보스 {(SIMULATION.BossDefeated ? "처치" : "미처치")}", 14, AMBER, bold: true);
            if (_firstBossAward)
            {
                Label(new Rect(x, y + 217f, 554f, 26f), "보스 최초 처치 · 특수 모듈 1개 획득", 15, VIOLET, bold: true);
            }
            Button(new Rect(x, panel.yMax - 68f, 554f, 42f), "정비소로 돌아가기  [Enter]", GREEN, ReturnToWorkshop);
        }

        private void DrawPause(float width, float height)
        {
            Dim(width, height);
            Rect panel = Centered(width, height, 375f, 164f);
            Fill(panel, PANEL);
            Label(new Rect(panel.x + 22f, panel.y + 20f, 331f, 40f), "일시 정지", 24, AMBER, TextAnchor.MiddleCenter, true);
            Button(new Rect(panel.x + 22f, panel.y + 92f, 331f, 41f), "계속하기  [Esc]", GREEN, () => _paused = false);
        }

        private void Button(Rect bounds, string label, Color accent, Action click, bool enabled = true)
        {
            Fill(bounds, enabled && bounds.Contains(_pointer) ? HOVER : CARD);
            if (enabled)
            {
                Fill(new Rect(bounds.x, bounds.y, 3f, bounds.height), accent);
                RegisterButton(bounds, click);
            }
            Label(bounds, label, 13, enabled ? accent : MUTED * 0.72f, TextAnchor.MiddleCenter, true);
        }

        private void RegisterButton(Rect bounds, Action click)
        {
            BUTTONS.Add((bounds, click));
        }

        private static string SkillName(SHIP_SKILL skill)
        {
            return skill switch
            {
                SHIP_SKILL.EARTHSHAKER => "지진 발생기",
                SHIP_SKILL.REACTION_CORE => "연쇄 반응 코어",
                SHIP_SKILL.CYCLONE_CORE => "회전 가속 코어",
                _ => "장착한 스킬 없음"
            };
        }

        private static string SkillDescription(SHIP_SKILL skill)
        {
            return skill switch
            {
                SHIP_SKILL.EARTHSHAKER => "고속으로 정타를 맞히면 충격파가 퍼집니다.",
                SHIP_SKILL.REACTION_CORE => "날아간 적이 충격을 더 오래, 더 강하게 전달합니다.",
                _ => "한 방향으로 빠르게 회전해 타격을 강화합니다."
            };
        }

        private static string Effect(WORKSHOP_STAT stat, int rank)
        {
            int units = PrototypeWorkshop.EffectUnits(rank);
            return stat switch
            {
                WORKSHOP_STAT.IMPACT_RETENTION => $"속도 손실 {units}% 감소",
                WORKSHOP_STAT.PICKUP_RADIUS => $"흡입 반경 +{units * 2}%",
                WORKSHOP_STAT.CHAIN_BONUS => $"보너스 비율 +{units * 0.5f:0.#}%p",
                WORKSHOP_STAT.MAX_HEALTH => $"체력 {100 + units}",
                WORKSHOP_STAT.DAMAGE_REDUCTION => $"받는 피해 {units * 0.5f:0.#}% 감소",
                WORKSHOP_STAT.REPAIR_STRENGTH => $"부품당 체력 {25f + units * 0.5f:0.#} 회복",
                _ => $"+{units}%"
            };
        }

        private static string Clock(float seconds)
        {
            int integral = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{integral / 60:00}:{integral % 60:00}";
        }

        private static float UiScale()
        {
            return Mathf.Max(0.15f, Mathf.Min(Screen.width / 1280f, Screen.height / 750f));
        }

        private static Vector2 GetPointer(Mouse mouse, float scale)
        {
            if (mouse == null)
            {
                return Vector2.negativeInfinity;
            }
            Vector2 pointer = mouse.position.ReadValue();
            return new Vector2(pointer.x, Screen.height - pointer.y) / scale;
        }

        private static Rect Centered(float width, float height, float panelWidth, float panelHeight)
        {
            return new Rect((width - panelWidth) * 0.5f, (height - panelHeight) * 0.5f, panelWidth, panelHeight);
        }

        private static void Dim(float width, float height)
        {
            Fill(new Rect(0f, 0f, width, height), new Color(0.021f, 0.028f, 0.04f, 0.77f));
        }

        private void Label(Rect bounds, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false)
        {
            _textStyle.fontSize = size;
            _textStyle.alignment = anchor;
            _textStyle.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            _textStyle.normal.textColor = color;
            GUI.Label(bounds, text, _textStyle);
        }

        private static void Meter(Rect bounds, float value, Color color)
        {
            Fill(bounds, CARD);
            bounds.width *= Mathf.Clamp01(value);
            Fill(bounds, color);
        }

        private static void Fill(Rect bounds, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(bounds, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
