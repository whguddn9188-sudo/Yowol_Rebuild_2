using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Yowol
{
    /// <summary>
    /// In-game UI built from code: HUD (HP, weapons, skills), boss bar, stage banner, warnings,
    /// guide dialogue, pause, game over and victory panels.
    /// </summary>
    public class GameUI : MonoBehaviour
    {
        public static GameUI Instance { get; private set; }

        Canvas canvas;
        RectTransform hud;
        Image hpFill; TextMeshProUGUI hpText;
        readonly Image[] weaponSlots = new Image[3];
        readonly Image[] weaponIcons = new Image[3];
        // Skill slots (E / Q). Size, position and icons come from GameTuning.json ("hud", "weapons").
        RectTransform skillRoot;
        readonly Image[] skillIcons = new Image[2];
        readonly Image[] skillCooldown = new Image[2];
        readonly TextMeshProUGUI[] skillKeys = new TextMeshProUGUI[2];
        readonly TextMeshProUGUI[] skillNames = new TextMeshProUGUI[2];
        readonly TextMeshProUGUI[] skillTimers = new TextMeshProUGUI[2];
        WeaponData shownSkillWeapon;
        bool weaponIconsApplied;
        RectTransform bossBar; Image bossFill; TextMeshProUGUI bossName; Health bossHealth;
        TextMeshProUGUI timerText, counterText;
        CanvasGroup banner; TextMeshProUGUI bannerTitle, bannerSub;
        CanvasGroup warning; TextMeshProUGUI warningText;
        CanvasGroup dialogue; TextMeshProUGUI dialogueName, dialogueBody, dialoguePrompt; Image dialoguePortrait;
        GameObject pausePanel, gameOverPanel, victoryPanel;
        TextMeshProUGUI victoryText;
        float shownHp = 1f;
        // Guide callout (top-center message from 잿빛의 불 that does NOT stop the game)
        CanvasGroup callout; TextMeshProUGUI calloutName, calloutBody; Image calloutPortrait;
        Coroutine calloutRoutine;
        // Red "enraged" film over the whole view (boss phase 2)
        Image enrageFilm; Coroutine filmRoutine;
        // Cutscene (full-screen stills)
        Canvas cutCanvas; CanvasGroup cutGroup; Image cutBlack; Image[] cutImages; TextMeshProUGUI cutCaption;

        public bool DialogueOpen { get; private set; }
        public bool CutsceneOpen { get; private set; }
        public bool Paused { get; private set; }

        public static GameUI Create()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[GameUI]");
            Instance = go.AddComponent<GameUI>();
            Instance.Build();
            return Instance;
        }

        void OnEnable() => GameTuning.Reloaded += RebuildSkillHud;
        void OnDisable() => GameTuning.Reloaded -= RebuildSkillHud;
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Build()
        {
            EnsureEventSystem();
            canvas = UIBuild.Canvas("Canvas", 100, transform);
            var root = canvas.transform;
            var a = GameAssets.I;

            // ---------------- HUD
            hud = UIBuild.Stretch("HUD", root);
            var hpBack = UIBuild.Image("HP_Frame", hud, a.hpFrame, Color.white, new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -36), new Vector2(560, 48));
            if (a.hpFrame == null) hpBack.color = new Color(0, 0, 0, 0.6f);
            hpFill = UIBuild.Image("HP_Fill", hpBack.transform, a.hpFill, new Color(1f, 0.45f, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(26, 0), new Vector2(508, 34));
            hpFill.type = Image.Type.Filled; hpFill.fillMethod = Image.FillMethod.Horizontal; hpFill.fillOrigin = 0;
            if (a.hpFill == null) hpFill.sprite = a.white;
            hpText = UIBuild.Text("HP_Text", hpBack.transform, "100 / 100", 24, Color.white, TextAlignmentOptions.Center,
                                  new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 1), new Vector2(500, 40));
            hpText.outlineWidth = 0.2f;

            string[] keys = { "1", "2", "3" };
            for (int i = 0; i < 3; i++)
            {
                var slot = UIBuild.Image("Weapon" + i, hud, a.slot, Color.white, new Vector2(0, 1), new Vector2(0, 1), new Vector2(44 + i * 92, -100), new Vector2(82, 82));
                if (a.slot == null) slot.color = new Color(0, 0, 0, 0.5f);
                weaponSlots[i] = slot;
                // Icon sprite is filled in Update from GameTuning.json → weapons[].icon (see RefreshWeaponIcons).
                weaponIcons[i] = UIBuild.Image("Icon", slot.transform, a.weaponIcons.Length > i ? a.weaponIcons[i] : null, Color.white,
                                               new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(66, 66), true);
                var k = UIBuild.Text("Key", slot.transform, keys[i], 20, new Color(1, 1, 1, 0.85f), TextAlignmentOptions.TopLeft,
                                     new Vector2(0, 1), new Vector2(0, 1), new Vector2(6, -2), new Vector2(30, 30));
                k.outlineWidth = 0.25f;
            }

            BuildSkillSlots();

            // ---------------- Boss bar
            bossBar = UIBuild.Rect("BossBar", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -40), new Vector2(1000, 70));
            var bb = UIBuild.Image("Back", bossBar, a.white, new Color(0.05f, 0.03f, 0.08f, 0.8f), new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(1000, 26));
            bossFill = UIBuild.Image("Fill", bb.transform, a.gaugeFill != null ? a.gaugeFill : a.white, new Color(0.7f, 0.35f, 1f),
                                     new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(4, 0), new Vector2(992, 18));
            bossFill.type = Image.Type.Filled; bossFill.fillMethod = Image.FillMethod.Horizontal;
            bossName = UIBuild.Text("Name", bossBar, "", 30, new Color(0.9f, 0.85f, 1f), TextAlignmentOptions.Bottom,
                                    new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, 6), new Vector2(1000, 44), true);
            bossName.outlineWidth = 0.2f;
            bossBar.gameObject.SetActive(false);
            timerText = UIBuild.Text("GimmickTimer", root, "", 72, new Color(1f, 0.4f, 0.5f), TextAlignmentOptions.Center,
                                     new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -165), new Vector2(600, 90), true);
            timerText.outlineWidth = 0.2f;
            counterText = UIBuild.Text("Counter", root, "", 40, new Color(0.85f, 0.7f, 1f), TextAlignmentOptions.Center,
                                       new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -105), new Vector2(900, 60), true);
            counterText.outlineWidth = 0.2f;

            // ---------------- Banner & warning
            var bannerRt = UIBuild.Rect("Banner", root, new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 220));
            banner = bannerRt.gameObject.AddComponent<CanvasGroup>(); banner.alpha = 0f; banner.blocksRaycasts = false;
            bannerTitle = UIBuild.Text("Title", bannerRt, "", 96, Color.white, TextAlignmentOptions.Center,
                                       new Vector2(0.5f, 0.6f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 130), true);
            bannerTitle.outlineWidth = 0.15f; bannerTitle.outlineColor = new Color32(10, 10, 30, 255);
            bannerSub = UIBuild.Text("Sub", bannerRt, "", 40, new Color(0.8f, 0.9f, 1f), TextAlignmentOptions.Center,
                                     new Vector2(0.5f, 0.15f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 60));

            var warnRt = UIBuild.Rect("Warning", root, new Vector2(0.5f, 0.78f), new Vector2(0.5f, 0.78f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600, 100));
            var warnBack = UIBuild.Image("Back", warnRt, a.white, new Color(0.25f, 0f, 0.1f, 0.55f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920, 90));
            warning = warnRt.gameObject.AddComponent<CanvasGroup>(); warning.alpha = 0f; warning.blocksRaycasts = false;
            warningText = UIBuild.Text("Text", warnRt, "", 46, new Color(1f, 0.75f, 0.8f), TextAlignmentOptions.Center,
                                       new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600, 90), true);

            // ---------------- Dialogue
            var dlg = UIBuild.Rect("Dialogue", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(60, -200), new Vector2(1500, 230));
            dialogue = dlg.gameObject.AddComponent<CanvasGroup>(); dialogue.alpha = 0f; dialogue.blocksRaycasts = false;
            UIBuild.Image("Back", dlg, a.white, new Color(0.03f, 0.04f, 0.08f, 0.82f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500, 230));
            UIBuild.Image("Line", dlg, a.white, new Color(0.55f, 0.75f, 1f, 0.7f), new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(1500, 3));
            dialoguePortrait = UIBuild.Image("Portrait", dlg, a.guidePortrait, Color.white, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(30, 0), new Vector2(180, 180), true);
            dialogueName = UIBuild.Text("Name", dlg, "", 34, new Color(0.7f, 0.85f, 1f), TextAlignmentOptions.TopLeft,
                                        new Vector2(0, 1), new Vector2(0, 1), new Vector2(240, -20), new Vector2(900, 46), true);
            dialogueBody = UIBuild.Text("Body", dlg, "", 36, Color.white, TextAlignmentOptions.TopLeft,
                                        new Vector2(0, 1), new Vector2(0, 1), new Vector2(240, -76), new Vector2(1200, 130));
            dialoguePrompt = UIBuild.Text("Prompt", dlg, "[Space]", 22, new Color(1, 1, 1, 0.6f), TextAlignmentOptions.BottomRight,
                                          new Vector2(1, 0), new Vector2(1, 0), new Vector2(-24, 16), new Vector2(300, 30));

            // ---------------- Guide callout (top center, game keeps running)
            var co = UIBuild.Rect("GuideCallout", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -122), new Vector2(1240, 178));
            callout = co.gameObject.AddComponent<CanvasGroup>(); callout.alpha = 0f; callout.blocksRaycasts = false;
            UIBuild.Image("Back", co, a.white, new Color(0.06f, 0.05f, 0.06f, 0.8f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240, 178));
            UIBuild.Image("Line", co, a.white, new Color(0.78f, 0.76f, 0.74f, 0.75f), new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(1240, 3));
            UIBuild.Image("LineBottom", co, a.white, new Color(1f, 0.25f, 0.25f, 0.6f), new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(1240, 2));
            calloutPortrait = UIBuild.Image("Portrait", co, a.guidePortrait, Color.white, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(132, 132), true);
            calloutName = UIBuild.Text("Name", co, "", 28, new Color(0.82f, 0.82f, 0.86f), TextAlignmentOptions.TopLeft,
                                       new Vector2(0, 1), new Vector2(0, 1), new Vector2(160, -12), new Vector2(900, 38), true);
            calloutBody = UIBuild.Text("Body", co, "", 28, Color.white, TextAlignmentOptions.TopLeft,
                                       new Vector2(0, 1), new Vector2(0, 1), new Vector2(160, -50), new Vector2(1050, 120));
            calloutBody.richText = true;
            calloutBody.outlineWidth = 0.15f;

            // ---------------- Enraged film (sits behind the HUD)
            enrageFilm = UIBuild.Image("EnrageFilm", root, CreateFilmSprite(), new Color(1f, 1f, 1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var frt = enrageFilm.rectTransform; frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one; frt.sizeDelta = Vector2.zero;
            enrageFilm.transform.SetAsFirstSibling();
            enrageFilm.enabled = false;

            // ---------------- Panels
            pausePanel = Panel(root, "일시정지", new[] { ("계속하기", (Action)TogglePause), ("스테이지 다시 시작", (Action)(() => { TogglePause(); GameFlow.RestartStage(); })), ("타이틀로", (Action)(() => { TogglePause(); GameFlow.Load(GameFlow.Title); })) });
            gameOverPanel = Panel(root, "쓰러졌습니다", new[] { ("다시 도전", (Action)GameFlow.RestartStage), ("타이틀로", (Action)(() => GameFlow.Load(GameFlow.Title))) });
            victoryPanel = Panel(root, "", new[] { ("타이틀로", (Action)(() => GameFlow.Load(GameFlow.Title))) });
            victoryText = victoryPanel.transform.Find("Title").GetComponent<TextMeshProUGUI>();
        }

        // ---------------------------------------------------------------- skill slots (E / Q)

        /// <summary>
        /// Builds the E/Q skill slots from GameTuning.json → "hud".
        /// Called again by <see cref="RebuildSkillHud"/> when the tuning changes while playing.
        /// </summary>
        void BuildSkillSlots()
        {
            if (skillRoot != null) Destroy(skillRoot.gameObject);
            var h = GameTuning.Data.hud;
            var a = GameAssets.I;
            skillRoot = UIBuild.Stretch("Skills", hud);
            string[] keys = { "E", "Q" };
            float slot = Mathf.Max(32f, h.skillSlotSize);
            float icon = Mathf.Clamp(h.skillIconSize, 16f, slot);
            for (int i = 0; i < 2; i++)
            {
                // E (i = 0) sits one spacing to the left of Q (i = 1).
                var pos = new Vector2(h.skillOffset.x - (1 - i) * h.skillSlotSpacing, h.skillOffset.y);
                var box = UIBuild.Image("Skill" + i, skillRoot, a.slot, Color.white, new Vector2(1, 0), new Vector2(1, 0), pos, new Vector2(slot, slot));
                if (a.slot == null) box.color = new Color(0, 0, 0, 0.5f);

                skillIcons[i] = UIBuild.Image("Icon", box.transform, null, Color.white,
                                              new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(icon, icon), true);
                skillIcons[i].enabled = false;

                skillCooldown[i] = UIBuild.Image("Cooldown", box.transform, a.white, new Color(0, 0, 0, 0.65f),
                                                 new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(icon * 0.94f, icon * 0.94f));
                skillCooldown[i].type = Image.Type.Filled; skillCooldown[i].fillMethod = Image.FillMethod.Radial360;
                skillCooldown[i].fillOrigin = (int)Image.Origin360.Top; skillCooldown[i].fillClockwise = false;

                skillKeys[i] = UIBuild.Text("Key", box.transform, keys[i], h.keyFontSize, Color.white, TextAlignmentOptions.TopLeft,
                                            new Vector2(0, 1), new Vector2(0, 1), new Vector2(8, -4), new Vector2(50, 44), true);
                skillKeys[i].outlineWidth = 0.25f;

                skillTimers[i] = UIBuild.Text("Timer", box.transform, "", h.timerFontSize, new Color(1f, 0.9f, 0.6f), TextAlignmentOptions.Center,
                                              new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(slot, slot * 0.6f));
                skillTimers[i].outlineWidth = 0.2f;

                skillNames[i] = UIBuild.Text("Name", box.transform, "", h.nameFontSize, new Color(1, 1, 1, 0.9f), TextAlignmentOptions.Center,
                                             new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(0, -4), new Vector2(slot + 60f, 30));
                skillNames[i].outlineWidth = 0.25f;
                skillNames[i].enabled = h.showSkillName;
            }
            shownSkillWeapon = null;
        }

        /// <summary>Re-reads the HUD numbers / icons (used by the Game Tuning window while playing).</summary>
        public void RebuildSkillHud()
        {
            if (hud == null) return;
            BuildSkillSlots();
            weaponIconsApplied = false;
        }

        void RefreshWeaponIcons(PlayerCombat combat)
        {
            for (int i = 0; i < weaponIcons.Length; i++)
            {
                var w = combat.weapons != null && i < combat.weapons.Length ? combat.weapons[i] : null;
                var sprite = GameTuning.WeaponIcon(w, i);
                weaponIcons[i].sprite = sprite;
                weaponIcons[i].enabled = sprite != null;
            }
            weaponIconsApplied = true;
        }

        void RefreshSkillIcons(WeaponData w)
        {
            var h = GameTuning.Data.hud;
            for (int i = 0; i < 2; i++)
            {
                var sprite = GameTuning.SkillIcon(w, i);
                skillIcons[i].sprite = sprite;
                skillIcons[i].enabled = sprite != null;
                // With an icon the key letter sits small in the corner; without one it fills the slot like before.
                var rt = skillKeys[i].rectTransform;
                if (sprite != null)
                {
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
                    rt.anchoredPosition = new Vector2(8, -4);
                    rt.sizeDelta = new Vector2(50, 44);
                    skillKeys[i].alignment = TextAlignmentOptions.TopLeft;
                    skillKeys[i].fontSize = h.keyFontSize;
                }
                else
                {
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = new Vector2(0, 6);
                    rt.sizeDelta = new Vector2(h.skillSlotSize, h.skillSlotSize * 0.6f);
                    skillKeys[i].alignment = TextAlignmentOptions.Center;
                    skillKeys[i].fontSize = h.keyFontSize * 1.6f;
                }
            }
            shownSkillWeapon = w;
        }

        GameObject Panel(Transform root, string title, (string, Action)[] buttons)
        {
            var p = UIBuild.Stretch("Panel_" + title, root);
            var bg = p.gameObject.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0.02f, 0.72f);
            var t = UIBuild.Text("Title", p, title, 80, Color.white, TextAlignmentOptions.Center,
                                 new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600, 260), true);
            t.outlineWidth = 0.1f;
            for (int i = 0; i < buttons.Length; i++)
                UIBuild.Button("Btn" + i, p, buttons[i].Item1, new Vector2(0, -40 - i * 100), new Vector2(460, 80), buttons[i].Item2);
            p.gameObject.SetActive(false);
            return p.gameObject;
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es.transform.SetParent(null);
        }

        // 매 프레임 같은 글자를 새로 만들지 않도록, 마지막으로 표시한 값을 기억해 둠.
        int lastHp = -1, lastMaxHp = -1;
        readonly int[] lastTimerSec = { -1, -1 };
        PlayerCombat cachedCombat;

        // ---------------------------------------------------------------- update

        void Update()
        {
            var pc = PlayerController.Instance;
            if (pc != null)
            {
                var h = pc.Health;
                shownHp = Mathf.MoveTowards(shownHp, h.Ratio, Time.unscaledDeltaTime * 1.5f);
                hpFill.fillAmount = shownHp;
                if (h.Current != lastHp || h.max != lastMaxHp)
                {
                    lastHp = h.Current;
                    lastMaxHp = h.max;
                    hpText.SetText("{0} / {1}", (float)h.Current, (float)h.max);   // 박싱 - 새 문자열 없음
                }
                if (cachedCombat == null || cachedCombat.gameObject != pc.gameObject)
                    cachedCombat = pc.GetComponent<PlayerCombat>();
                var combat = cachedCombat;
                if (!weaponIconsApplied) RefreshWeaponIcons(combat);
                for (int i = 0; i < 3; i++)
                {
                    bool sel = combat.weaponIndex == i;
                    weaponSlots[i].transform.localScale = Vector3.one * (sel ? 1.12f : 0.92f);
                    weaponSlots[i].color = sel ? Color.white : new Color(1, 1, 1, 0.55f);
                    weaponIcons[i].color = sel ? Color.white : new Color(1, 1, 1, 0.45f);
                }
                var w = combat.Weapon;
                if (w != shownSkillWeapon) RefreshSkillIcons(w);
                float dim = GameTuning.Data.hud.cooldownIconBrightness;
                for (int i = 0; i < 2; i++)
                {
                    float ratio = combat.CooldownRatio(i);
                    float rem = combat.CooldownRemaining(i);
                    skillCooldown[i].fillAmount = ratio;
                    skillIcons[i].color = ratio > 0f ? new Color(dim, dim, dim, 1f) : Color.white;
                    int sec = rem > 0.05f ? Mathf.CeilToInt(rem) : 0;
                    if (sec != lastTimerSec[i])
                    {
                        lastTimerSec[i] = sec;
                        if (sec > 0) skillTimers[i].SetText("{0}", (float)sec);
                        else skillTimers[i].SetText("");
                    }
                    skillNames[i].text = i == 0 ? w.skill1Name : w.skill2Name;
                }
            }

            if (bossHealth != null)
                bossFill.fillAmount = Mathf.MoveTowards(bossFill.fillAmount, bossHealth.Ratio, Time.unscaledDeltaTime * 0.8f);

            if (GameInput.PausePressed && !gameOverPanel.activeSelf && !victoryPanel.activeSelf && !DialogueOpen && !CutsceneOpen &&
                (pc == null || !pc.IsDead) && !ScreenFader.Instance.Busy)
                TogglePause();
        }

        // ---------------------------------------------------------------- API

        public void SetHudVisible(bool v) => hud.gameObject.SetActive(v);

        public void TogglePause()
        {
            Paused = !Paused;
            pausePanel.SetActive(Paused);
            Time.timeScale = Paused ? 0f : 1f;
            GameInput.Locked = Paused || DialogueOpen;
        }

        public void ShowGameOver() => gameOverPanel.SetActive(true);

        public void ShowVictory(string text)
        {
            victoryText.text = text;
            victoryPanel.SetActive(true);
        }

        public void ShowBoss(string displayName, Health health)
        {
            bossHealth = health;
            bossName.text = displayName;
            bossFill.fillAmount = 0f;
            bossBar.gameObject.SetActive(true);
        }

        public void HideBoss() => bossBar.gameObject.SetActive(false);

        /// <summary>Large countdown under the boss bar (negative hides it).</summary>
        public void SetTimer(float seconds)
        {
            timerText.text = seconds < 0f ? "" : seconds.ToString(seconds < 5f ? "0.0" : "0");
            timerText.color = seconds < 5f ? new Color(1f, 0.25f, 0.3f) : new Color(1f, 0.6f, 0.65f);
        }

        /// <summary>Small status line under the boss bar, e.g. "사슬 2/3" (empty hides it).</summary>
        public void SetCounter(string text) => counterText.text = text ?? "";

        public void ShowBanner(string title, string sub, float hold = 0.65f) => StartCoroutine(BannerRoutine(title, sub, hold));

        IEnumerator BannerRoutine(string title, string sub, float hold)
        {
            bannerTitle.text = title;
            bannerSub.text = sub;

            // 0.15초 동안 서서히 나타남
            yield return FadeGroup(banner, 0f, 1f, 0.15f);

            // 0.65초 동안 제목 유지
            yield return new WaitForSecondsRealtime(hold);

            // 0.2초 동안 서서히 사라짐
            yield return FadeGroup(banner, 1f, 0f, 0.4f);
        }

        public void ShowWarning(string text, float hold = 2.2f)
        {
            StopCoroutine(nameof(WarningRoutine));
            StartCoroutine(WarningRoutine(text, hold));
        }

        IEnumerator WarningRoutine(string text, float hold)
        {
            warningText.text = text;
            yield return FadeGroup(warning, warning.alpha, 1f, 0.3f);
            yield return new WaitForSecondsRealtime(hold);
            yield return FadeGroup(warning, 1f, 0f, 0.5f);
        }

        static IEnumerator FadeGroup(CanvasGroup g, float from, float to, float dur)
        {
            for (float t = 0; t < dur; t += Time.unscaledDeltaTime)
            {
                g.alpha = Mathf.Lerp(from, to, t / dur);
                yield return null;
            }
            g.alpha = to;
        }

        /// <summary>Show dialogue lines one by one (typewriter). Locks gameplay input until finished.</summary>
        public IEnumerator Dialogue(string speaker, IList<string> lines, Sprite portrait = null)
        {
            DialogueOpen = true;
            GameInput.Locked = true;
            Time.timeScale = 0f;          // the world waits while the guide talks
            dialogueName.text = speaker;
            dialoguePortrait.sprite = portrait != null ? portrait : GameAssets.I.guidePortrait;
            dialoguePortrait.enabled = dialoguePortrait.sprite != null;
            dialogueBody.rectTransform.anchoredPosition = new Vector2(dialoguePortrait.enabled ? 240 : 50, -76);
            dialogueName.rectTransform.anchoredPosition = new Vector2(dialoguePortrait.enabled ? 240 : 50, -20);
            yield return FadeGroup(dialogue, 0f, 1f, 0.25f);
            foreach (var line in lines)
            {
                dialogueBody.text = line;
                dialogueBody.maxVisibleCharacters = 0;
                dialoguePrompt.enabled = false;
                yield return null;
                int total = line.Length;
                float t = 0f;
                while (dialogueBody.maxVisibleCharacters < total)
                {
                    if (GameInput.AdvancePressed) { dialogueBody.maxVisibleCharacters = total; yield return null; break; }
                    t += Time.unscaledDeltaTime;
                    dialogueBody.maxVisibleCharacters = Mathf.Min(total, Mathf.FloorToInt(t / 0.035f));
                    yield return null;
                }
                dialoguePrompt.enabled = true;
                while (!GameInput.AdvancePressed) yield return null;
                AudioHub.Sfx(GameAssets.I.sfxUiClick, 0.4f, 0f);
                yield return null;
            }
            yield return FadeGroup(dialogue, 1f, 0f, 0.2f);
            yield return null;   // swallow the key press that closed the box
            DialogueOpen = false;
            GameInput.Locked = Paused;
            if (!Paused) Time.timeScale = 1f;
        }

        // ---------------------------------------------------------------- guide callout (no pause)

        /// <summary>
        /// The guide (잿빛의 불) speaks in a box at the top center while the game keeps running.
        /// Supports TMP rich text, e.g. "&lt;color=#FF3030&gt;왼쪽&lt;/color&gt;". Returns the time until the text is fully shown.
        /// </summary>
        public float GuideCallout(string speaker, string text, float hold = 3f, float charDelay = 0.03f)
        {
            if (calloutRoutine != null) StopCoroutine(calloutRoutine);
            calloutName.text = speaker;
            calloutPortrait.sprite = GameAssets.I.guidePortrait;
            calloutPortrait.enabled = calloutPortrait.sprite != null;
            float x = calloutPortrait.enabled ? 160f : 30f;
            calloutName.rectTransform.anchoredPosition = new Vector2(x, -12);
            calloutBody.rectTransform.anchoredPosition = new Vector2(x, -50);
            calloutBody.text = text;
            calloutBody.maxVisibleCharacters = 0;
            calloutBody.ForceMeshUpdate();
            int total = calloutBody.textInfo.characterCount;
            calloutRoutine = StartCoroutine(CalloutRoutine(total, hold, charDelay));
            return total * charDelay + 0.2f;
        }

        public void HideGuideCallout()
        {
            if (calloutRoutine != null) StopCoroutine(calloutRoutine);
            calloutRoutine = StartCoroutine(FadeGroup(callout, callout.alpha, 0f, 0.25f));
        }

        IEnumerator CalloutRoutine(int total, float hold, float charDelay)
        {
            AudioHub.Sfx(GameAssets.I.sfxUiClick, 0.5f, 0f);
            yield return FadeGroup(callout, callout.alpha, 1f, 0.2f);
            float t = 0f;
            while (calloutBody.maxVisibleCharacters < total)
            {
                t += Time.unscaledDeltaTime;
                calloutBody.maxVisibleCharacters = Mathf.Min(total, Mathf.FloorToInt(t / Mathf.Max(0.001f, charDelay)));
                yield return null;
            }
            yield return new WaitForSecondsRealtime(hold);
            yield return FadeGroup(callout, 1f, 0f, 0.4f);
            calloutRoutine = null;
        }

        // ---------------------------------------------------------------- enraged red film

        /// <summary>Red tint over the whole view (stronger at the edges). strength 0 = off.</summary>
        public void SetEnrageFilm(float strength, float fade = 0.6f)
        {
            if (filmRoutine != null) StopCoroutine(filmRoutine);
            filmRoutine = StartCoroutine(FilmRoutine(strength, fade));
        }

        IEnumerator FilmRoutine(float to, float fade)
        {
            enrageFilm.enabled = true;
            float from = enrageFilm.color.a;
            for (float t = 0; t < fade; t += Time.unscaledDeltaTime)
            {
                enrageFilm.color = new Color(1f, 1f, 1f, Mathf.Lerp(from, to, t / fade));
                yield return null;
            }
            enrageFilm.color = new Color(1f, 1f, 1f, to);
            enrageFilm.enabled = to > 0.001f;
            filmRoutine = null;
        }

        /// <summary>Soft red vignette: a light red wash in the middle, deeper red toward the edges.</summary>
        static Sprite CreateFilmSprite()
        {
            const int w = 160, h = 90;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "EnrageFilm" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = (x + 0.5f) / w * 2f - 1f, dy = (y + 0.5f) / h * 2f - 1f;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 0.9f));
                    float edge = Mathf.SmoothStep(0.35f, 1.1f, r);
                    float alpha = 0.13f + 0.42f * edge;          // centre ~13%, corners ~55%
                    px[y * w + x] = new Color(0.85f, 0.04f, 0.06f, alpha);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        // ---------------------------------------------------------------- cutscene (full-screen stills)

        void EnsureCutsceneCanvas()
        {
            if (cutCanvas != null) return;
            cutCanvas = UIBuild.Canvas("CutsceneCanvas", 150, transform);
            var root = cutCanvas.transform;
            var rt = UIBuild.Stretch("Cutscene", root);
            cutGroup = rt.gameObject.AddComponent<CanvasGroup>();
            cutGroup.blocksRaycasts = false;
            cutBlack = rt.gameObject.AddComponent<Image>();
            cutBlack.color = Color.black;
            cutBlack.raycastTarget = false;
            var stillsRoot = UIBuild.Stretch("Stills", rt);
            cutImages = new Image[2];
            for (int i = 0; i < 2; i++)
            {
                var irt = UIBuild.Stretch("Still" + i, stillsRoot);
                var img = irt.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                img.preserveAspect = false;
                var fit = irt.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = 16f / 9f;
                img.color = new Color(1, 1, 1, 0);
                cutImages[i] = img;
            }
            // letterbox bars + caption
            UIBuild.Image("BarTop", rt, GameAssets.I.white, Color.black, new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(2400, 90));
            UIBuild.Image("BarBottom", rt, GameAssets.I.white, Color.black, new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(2400, 120));
            cutCaption = UIBuild.Text("Caption", rt, "", 40, new Color(0.95f, 0.93f, 0.97f), TextAlignmentOptions.Center,
                                      new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(1700, 80), true);
            cutCaption.outlineWidth = 0.2f;
            cutCanvas.gameObject.SetActive(false);
        }

        /// <summary>
        /// Plays full-screen stills with cross-fades. The world is frozen (timeScale 0) and input is locked.
        /// <paramref name="onCovered"/> runs while the screen is fully covered (swap sprites, move the boss, ...).
        /// Space / Enter skips to the next still.
        /// </summary>
        public IEnumerator Cutscene(IList<Sprite> stills, IList<string> captions, float perImage = 1.7f, Action onCovered = null)
        {
            EnsureCutsceneCanvas();
            CutsceneOpen = true;
            GameInput.Locked = true;
            Time.timeScale = 0f;
            HideGuideCallout();
            cutCanvas.gameObject.SetActive(true);
            cutGroup.alpha = 0f;
            cutCaption.text = "";
            foreach (var img in cutImages) { img.color = new Color(1, 1, 1, 0); img.sprite = null; }
            yield return FadeGroup(cutGroup, 0f, 1f, 0.45f);
            onCovered?.Invoke();

            int cur = 0;
            int count = stills != null ? stills.Count : 0;
            for (int i = 0; i < count; i++)
            {
                if (stills[i] == null) continue;
                var next = cutImages[cur];
                var prev = cutImages[1 - cur];
                next.sprite = stills[i];
                next.transform.SetAsLastSibling();      // inside "Stills": the new still draws over the previous one
                string cap = captions != null && i < captions.Count ? captions[i] : "";
                cutCaption.text = cap ?? "";
                cutCaption.alpha = 0f;
                const float xfade = 0.45f;
                float hold = Mathf.Max(xfade, perImage);
                for (float t = 0; t < hold; t += Time.unscaledDeltaTime)
                {
                    float k = Mathf.Clamp01(t / xfade);
                    next.color = new Color(1, 1, 1, k);
                    next.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.0f, 1.06f, t / hold);   // slow push-in
                    cutCaption.alpha = Mathf.Clamp01((t - 0.25f) / 0.35f);
                    if (t > xfade && GameInput.AdvancePressed) break;
                    yield return null;
                }
                next.color = Color.white;
                prev.color = new Color(1, 1, 1, 0);
                cur = 1 - cur;
                yield return null;
            }

            // fade the last still to black, then reveal the game
            var last = cutImages[1 - cur];
            for (float t = 0; t < 0.4f; t += Time.unscaledDeltaTime)
            {
                last.color = new Color(1, 1, 1, 1f - t / 0.4f);
                cutCaption.alpha = 1f - t / 0.4f;
                yield return null;
            }
            last.color = new Color(1, 1, 1, 0);
            cutCaption.text = "";
            Time.timeScale = Paused ? 0f : 1f;
            yield return FadeGroup(cutGroup, 1f, 0f, 0.6f);
            cutCanvas.gameObject.SetActive(false);
            CutsceneOpen = false;
            GameInput.Locked = Paused || DialogueOpen;
        }
    }
}
