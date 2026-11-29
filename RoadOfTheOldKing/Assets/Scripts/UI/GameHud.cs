using RoadOfTheOldKing.Enemies;
using System.Collections.Generic;
using RoadOfTheOldKing.Combat;
using RoadOfTheOldKing.Player;
using RoadOfTheOldKing.Progression;
using RoadOfTheOldKing.Weapons;
using RoadOfTheOldKing.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace RoadOfTheOldKing.UI
{
    // Contextual HUD (placeholder art, production structure). Lives on the Player prefab and only
    // presents: it reads gameplay components and events and never edits gameplay or save state.
    //  Corner vitals (pixel art: health, flasks; stamina too with HudSettings.AlwaysShowVitals) appear on
    //  damage, healing or combat and hide after a hold once full and safe.
    //  Stamina otherwise is a pixel arc over the hero, shown in combat or while below full.
    //  One interaction prompt above the object the interaction selector actually chose.
    //  Weapon-away chip, charge bar near the player, reward receipts, one Tutorial hint. Inventory lives in CollectionMenu.
    // The charge bar and stamina arc are world-space documents (WorldUIDocument); the rest is a screen panel. The prompt
    // and the tutorial cue are screen chips anchored to world points, so they keep the kit's UI pixel size at every zoom
    // (user, 17 Oct); LateUpdate places them after the camera has moved (CameraFollow2D), hence the late execution order.
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerHealth)), DefaultExecutionOrder(1000)]
    public sealed class GameHud : MonoBehaviour
    {
        [SerializeField] private VisualTreeAsset layout;
        [SerializeField] private PanelSettings panelSettings;
        [Header("World space")]
        [SerializeField] private PanelSettings worldPanel;
        [SerializeField] private VisualTreeAsset chargeLayout;
        [SerializeField] private VisualTreeAsset staminaArcLayout;
        [Tooltip("Height above the player's pivot of the stamina arc's lowest pixel (world units). 44 px clears " +
            "the carried halberd by 1 px in every hold, walk bob included, for the 18 px / 85° arc (the far-side holds set the limit).")]
        [SerializeField] private float arcBottomHeight = 44f / 16f;
        [Tooltip("Seconds for the stamina arc to fade in, then out.")]
        [SerializeField] private Vector2 arcFade = new Vector2(.15f, .4f);
        [Header("Corner vitals")]
        [Tooltip("Bar length in art pixels per point of maximum health or stamina, so bars grow with their maximum.")]
        [SerializeField, Min(.05f)] private float barPixelsPerPoint = .5f;
        [Tooltip("Seconds the vitals stay after everything is full and no threat remains.")]
        [SerializeField, Min(0f)] private float vitalsHold = 3f;
        [Tooltip("World offset above an interactable where its prompt appears.")]
        [SerializeField] private float promptHeight = 1.25f;
        [Tooltip("World offset below the player's pivot for the charge bar.")]
        [SerializeField] private float chargeOffset = -0.35f;
        [Header("Hurt vignette")]
        [Tooltip("Screen-edge flash strength when the player takes damage.")]
        [SerializeField, Range(0f, 1f)] private float hurtFlash = .55f;
        [SerializeField, Min(.05f)] private float hurtFade = .45f;
        [Tooltip("Health share below which the edges pulse like a heartbeat.")]
        [SerializeField, Range(0f, 1f)] private float lowHealth = .3f;
        [SerializeField, Range(0f, 1f)] private float lowHealthPulse = .3f;
        [SerializeField, Min(.2f)] private float heartbeatPeriod = 1.1f;
        [Header("Rewards")]
        [Tooltip("Very quiet clink for every bronze coin gain (user, 22 Oct).")]
        [SerializeField] private AudioClip coinSound;
        [SerializeField, Range(0f, 1f)] private float coinVolume = .3f;

        public static GameHud Active { get; private set; }
        private AudioSource coinSpeaker;

        private UIDocument document;
        // Corner art is authored in art pixels and drawn at 2 reference px each: the kit's UI pixel (Kit.uss).
        private const float HudPixel = 2f;
        private VisualElement root, vignette, vitals, healthBar, healthFill, staminaRow, staminaBar, staminaFill, staminaDebt, flaskRow;
        private VisualElement weaponAway, chargeFill, receipts, hint;
        // Announcements (place names and events, HudNotifications): one element, one fade on unscaled time (lighting
        // a fire does not pause the world); the hold shortens down the tiers.
        private const float AnnounceIn = .6f, AnnounceOut = 1f, RegionHold = 2.6f, LandmarkHold = 2.2f, EventHold = 1.6f;
        private VisualElement areaBanner, areaColumn;
        // Boss bar (Dark Souls style): name and a long bar along the bottom while a boss is fought. A pale segment
        // trails each hit and drains after a short hold; on defeat the bar empties, holds, then fades.
        private const float BossBarWidth = 476f, BossLagHold = .55f, BossLagRate = .45f, BossDefeatHold = 1.8f;
        private VisualElement bossPanel, bossFill, bossLag;
        private Label bossName;
        private RoadOfTheOldKing.Enemies.BossHealthBar boss;
        private float bossShown = 1f, bossLagged = 1f, bossLagFrom, bossDefeatedAt = -1f;
        private readonly List<Label> areaLabels = new List<Label>();
        private Announcement? announcing;
        private bool announcingSeen;
        private int announcingVisibleFrame = -1;
        private float announcedAt = float.NegativeInfinity;
        private readonly List<VisualElement> flaskIcons = new List<VisualElement>();
        private WorldUIDocument charge, staminaArc;
        private VisualElement promptChip, cueChip, speechChip;
        private VisualElement signBox;
        // Saving (FromSoftware style, user 19 Nov: "have it actually pop up on screen somewhere"): a small gold flame
        // blinks faintly in the top-right corner while progress reaches disk.
        private VisualElement saveFlame;
        private float savedAt = float.NegativeInfinity;
        private const float SaveShow = 1.6f, SaveBlinks = 2f;
        private Label speechText;
        private Vector3? promptAnchor, cueAnchor;
        private Label tutorialText;
        private bool promptVisible;
        private PixelArc arc;
        private PlayerFlask flask;
        private Label weaponAwayText, promptText, hintText;
        private PlayerHealth player;
        private Damageable playerDamageable;
        private PlayerStamina stamina;
        private PlayerCombatController combat;
        private PlayerBonfireInteraction interaction;
        private PauseMenuController pauseMenu;
        private GameSession session;
        private float vitalsUntil, hurtAmount;
        private Texture2D vignetteTexture;
        private int receiptsVersion = -1;
        private float arcAlpha;

        private void Awake()
        {
            player = GetComponent<PlayerHealth>();
            // Read directly: PlayerHealth.Health is only set in its own Awake, which may run after this OnEnable.
            playerDamageable = GetComponent<Damageable>();
            stamina = GetComponent<PlayerStamina>();
            flask = GetComponent<PlayerFlask>();
            combat = GetComponent<PlayerCombatController>();
            interaction = GetComponent<PlayerBonfireInteraction>();
            pauseMenu = GetComponent<PauseMenuController>();
        }

        private void OnEnable()
        {
            Active = this;
            if (!Build()) { enabled = false; return; }
            if (playerDamageable != null) playerDamageable.HitReceived += OnPlayerHit;
            if (flask != null) flask.DrinkRefused += OnFlaskEmpty;
            Subscribe();
            Reveal();
            GameSession.ProgressSaved += OnProgressSaved;
        }

        private void OnProgressSaved() => savedAt = Time.unscaledTime;

        // Two faint blinks, then gone.
        private void UpdateSaveFlame()
        {
            float t = Time.unscaledTime - savedAt;
            float blink = t < 0f || t > SaveShow ? 0f : Mathf.Sin(Mathf.Clamp01(t / SaveShow) * Mathf.PI * SaveBlinks);
            saveFlame.style.opacity = blink * blink * .85f;
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
            GameSession.ProgressSaved -= OnProgressSaved;
            if (playerDamageable != null) playerDamageable.HitReceived -= OnPlayerHit;
            if (flask != null) flask.DrinkRefused -= OnFlaskEmpty;
            Unsubscribe();
            if (root != null) root.style.display = DisplayStyle.None;
            if (charge != null) charge.Show(false);
            promptAnchor = cueAnchor = null;
            if (staminaArc != null) staminaArc.Show(false);
            arcAlpha = 0f;
        }

        private void OnDestroy()
        {
            if (document != null) Destroy(document.gameObject);
            if (vignetteTexture != null) Destroy(vignetteTexture);
        }

        private bool Build()
        {
            if (document != null) { root.style.display = DisplayStyle.Flex; return true; }
            if (layout == null || panelSettings == null || worldPanel == null || chargeLayout == null || staminaArcLayout == null)
            { Debug.LogError("GameHud needs its layouts and panel settings.", this); return false; }
            var child = new GameObject("HUD UI"); child.SetActive(false); child.transform.SetParent(transform, false);
            document = child.AddComponent<UIDocument>(); document.panelSettings = panelSettings; document.visualTreeAsset = layout;
            child.SetActive(true);
            root = document.rootVisualElement.Q("hud-root");
            vitals = root.Q("vitals"); healthBar = root.Q("health-bar"); healthFill = root.Q("health-fill");
            staminaRow = root.Q("stamina-row"); staminaBar = root.Q("stamina-bar"); staminaFill = root.Q("stamina-fill"); staminaDebt = root.Q("stamina-debt");
            flaskRow = root.Q("flask-row");
            weaponAway = root.Q("weapon-away"); weaponAwayText = root.Q<Label>("weapon-away-text");
            charge = WorldUIDocument.Create("Charge bar", transform, worldPanel, chargeLayout, 30005, Pivot.TopCenter);
            chargeFill = charge.Q<VisualElement>("charge-fill");
            staminaArc = WorldUIDocument.Create("Stamina arc", transform, worldPanel, staminaArcLayout, 30008, Pivot.BottomCenter);
            arc = staminaArc.Q<PixelArc>("stamina-arc");
            receipts = root.Q("receipts");
            hint = root.Q("hint"); hintText = root.Q<Label>("hint-text");
            foreach (var label in new[] { weaponAwayText, hintText }) label.enableRichText = true;
            BuildAreaBanner();
            promptChip = AnchoredChip("prompt-chip", out promptText);
            saveFlame = new VisualElement { name = "save-flame", pickingMode = PickingMode.Ignore };
            root.Add(saveFlame); saveFlame.style.opacity = 0f;
            cueChip = AnchoredChip("cue-chip", out tutorialText);
            speechChip = AnchoredChip("speech-chip", out speechText);
            signBox = new VisualElement { name = "sign-box", pickingMode = PickingMode.Ignore };
            root.Add(signBox); SetVisible(signBox, false);
            charge.Show(false); staminaArc.Show(false); SetVisible(hint, false);
            SetVisible(weaponAway, false); SetVisible(areaBanner, false);
            BuildBossBar();
            BuildVignette();
            return true;
        }

        // The place name: a soft ink band in stepped layers (no blur) behind eight ink copies one UI pixel out,
        // which form the outline (a raster font has no outline pass), over the stone-light name, with the kit
        // divider beneath sized to the name. The band keeps the name readable over bright paths and water.
        private void BuildAreaBanner()
        {
            areaBanner = new VisualElement { name = "area-banner", pickingMode = PickingMode.Ignore };
            var column = new VisualElement { name = "area-column", pickingMode = PickingMode.Ignore };
            for (int step = 0; step < 4; step++)
            {
                var band = new VisualElement { pickingMode = PickingMode.Ignore };
                band.AddToClassList("area-band");
                band.AddToClassList("area-band-" + step);
                column.Add(band);
            }
            var title = new VisualElement { name = "area-title", pickingMode = PickingMode.Ignore };
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;
                    var outline = new Label { pickingMode = PickingMode.Ignore };
                    outline.AddToClassList("area-outline");
                    outline.style.left = dx * HudPixel; outline.style.top = dy * HudPixel;
                    title.Add(outline); areaLabels.Add(outline);
                }
            var text = new Label { name = "area-text", pickingMode = PickingMode.Ignore };
            title.Add(text); areaLabels.Add(text);
            var rule = new VisualElement { name = "area-rule", pickingMode = PickingMode.Ignore };
            rule.AddToClassList("kit-divider");
            var gem = new VisualElement { pickingMode = PickingMode.Ignore };
            gem.AddToClassList("kit-gem");
            rule.Add(gem);
            column.Add(title); column.Add(rule); areaBanner.Add(column); root.Add(areaBanner);
            areaColumn = column;
        }

        // A screen chip for a world-anchored label (prompt, tutorial cue): kit art at UI pixel size; LateUpdate places it.
        private VisualElement AnchoredChip(string chipName, out Label label)
        {
            var chip = new VisualElement { name = chipName, pickingMode = PickingMode.Ignore };
            chip.AddToClassList("kit-chip"); chip.AddToClassList("anchored-chip");
            label = new Label { pickingMode = PickingMode.Ignore, enableRichText = true };
            chip.Add(label); root.Add(chip); SetVisible(chip, false);
            return chip;
        }

        // After the camera moved and the body's interpolation was applied: the hero's meters follow the drawn
        // sprite, and each chip's bottom centre (USS translate) goes on its world point.
        private void LateUpdate()
        {
            if (document == null) return;
            if (arcAlpha > 0f) staminaArc.Place(transform.position + Vector3.up * arcBottomHeight);
            charge.Place(transform.position + Vector3.up * chargeOffset);
            var view = Camera.main;
            if (root?.panel == null || view == null) return;
            PlaceAnchored(promptChip, promptAnchor, view);
            PlaceAnchored(cueChip, cueAnchor, view);
            if (HudNotifications.Speaker != null)
                PlaceAnchored(speechChip, HudNotifications.Speaker.position + Vector3.up * HudNotifications.SpeechHeight, view);
        }

        private void PlaceAnchored(VisualElement chip, Vector3? anchor, Camera view)
        {
            if (chip == null || !anchor.HasValue) return;
            Vector2 point = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, anchor.Value, view);
            // Whole screen pixels, not the 2 px UI grid: the camera glides, so the world moves a screen pixel at a
            // time and a chip stepping 2 reference px (4 screen px at 1080p) visibly vibrates against it.
            float screenPerPanel = Screen.height / Mathf.Max(1f, root.panel.visualTree.layout.height);
            chip.style.left = Mathf.Round(point.x * screenPerPanel) / screenPerPanel;
            chip.style.top = Mathf.Round(point.y * screenPerPanel) / screenPerPanel;
            // A chip that would sit on a place name or event gives way while it shows, fading with it (23 Nov: a bonfire's
            // "Light Bonfire" landed on "The Old Mill" as the hero walked in).
            float bannerAlpha = areaColumn != null && areaBanner.resolvedStyle.display == DisplayStyle.Flex ? areaBanner.resolvedStyle.opacity : 0f;
            bool under = bannerAlpha > 0f && chip.worldBound.Overlaps(areaColumn.worldBound);
            chip.style.opacity = under ? 1f - bannerAlpha : 1f;
        }

        private void Subscribe()
        {
            if (session != null || GameSession.Instance == null) return;
            session = GameSession.Instance;
            session.Rewards.ShardCollected += OnShard;
            session.Rewards.CoinsCollected += OnCoins;
            session.Rewards.ToolCollected += OnTool;
            session.Rewards.HeartFragmentCollected += OnFragment;
        }

        private void Unsubscribe()
        {
            if (session == null) return;
            session.Rewards.ShardCollected -= OnShard;
            session.Rewards.CoinsCollected -= OnCoins;
            session.Rewards.ToolCollected -= OnTool;
            session.Rewards.HeartFragmentCollected -= OnFragment;
            session = null;
        }

        // Every hit shows on the HUD; only a fire's burn isn't reported as a fight (it would hold back tutorial hints).
        private void OnPlayerHit(CombatHit hit)
        {
            if (hit.Kind != AttackKind.Burn) EncounterState.ReportThreat();
            Reveal(); if (hit.Damage > 0) hurtAmount = 1f;
        }
        private void OnCoins(int amount, int total)
        {
            HudNotifications.Post("Bronze Coins +" + amount + " · " + total);
            if (coinSound == null) return;
            if (coinSpeaker == null)
            {
                coinSpeaker = gameObject.AddComponent<AudioSource>();
                Audio.AudioChannels.Route(coinSpeaker, Audio.AudioChannel.Effects);
                coinSpeaker.playOnAwake = false;
                coinSpeaker.spatialBlend = 0f;
            }
            coinSpeaker.PlayOneShot(coinSound, coinVolume);
        }
        private void OnTool(WorldTool tool) => HudNotifications.Post(WorldToolNames.Display(tool) + " acquired", 4.5f);
        private void OnShard(int total) => HudNotifications.Post("Sun Shard +1 · " + total);
        private void OnFragment(int total, bool completedHeart) => HudNotifications.Post(completedHeart
            ? "Max health " + player.Health.MaxHealth
            : "Heart fragment " + total % HeartFragmentProgression.FragmentsPerHeart + "/" + HeartFragmentProgression.FragmentsPerHeart, 4.5f);

        private void Reveal() => vitalsUntil = Time.time + vitalsHold;
        private void OnFlaskEmpty() { Reveal(); HudNotifications.Post("No flasks. Rest to refill."); }

        private void Update()
        {
            if (document == null) return;
            Subscribe();
            bool menuOpen = MenuStack.IsAnyOpen || (interaction != null && interaction.IsOpen) || (pauseMenu != null && pauseMenu.BlocksGameplay);
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ROTOK_DEV_TOOLS
            menuOpen |= DevToolsPanel.CapturesInput;
#endif
            bool alive = player.IsAlive;

            UpdateVitals();
            UpdateStaminaArc(alive && !menuOpen);
            UpdateVignette(alive);
            bool scripted = GetComponent<PlayerControlLocks>()?.IsLocked == true && !menuOpen;
            UpdateWeaponAway(alive && !menuOpen && !scripted && !HudNotifications.HintCompleted && !HudNotifications.HintWorldPosition.HasValue);
            // An event owns the moment: the next prompt (Rest after lighting) waits until it has faded.
            UpdatePrompt(alive && !menuOpen && !scripted && !EventShowing());
            UpdateCharge(alive && !menuOpen);
            UpdateReceipts();
            SetVisible(receipts, alive && !menuOpen && !scripted && !EncounterState.InCombat && !HudNotifications.HintCompleted);
            UpdateSign(alive && !menuOpen && !scripted);
            UpdateHint(alive && !menuOpen && !scripted && HudNotifications.Sign == null);
            UpdateSpeech(alive && !menuOpen && !scripted);
            var game = GameSession.Instance;
            // An event may play through a scripted moment (lighting a fire); a place name waits for a clear screen.
            UpdateAnnouncement(alive && !menuOpen, alive && !menuOpen && !scripted && (game == null || !game.IsLoading));
            UpdateBoss(alive && !menuOpen);
            UpdateSaveFlame();
        }

        private static float Hold(AnnouncementTier tier) =>
            tier == AnnouncementTier.Region ? RegionHold : tier == AnnouncementTier.Landmark ? LandmarkHold : EventHold;

        private bool EventShowing() => announcing.HasValue && announcing.Value.Tier == AnnouncementTier.Event &&
            Time.unscaledTime - announcedAt <= AnnounceIn + EventHold + AnnounceOut;

        // One at a time from the queue: fade in, hold, fade out. Hidden (its clock still running) while something covers it.
        private void UpdateAnnouncement(bool clearForEvents, bool clearForPlaces)
        {
            if (announcing.HasValue && Time.unscaledTime - announcedAt > AnnounceIn + Hold(announcing.Value.Tier) + AnnounceOut)
                announcing = null;
            if (!announcing.HasValue && HudNotifications.TryPeekAnnouncement(out var next) &&
                (next.Tier == AnnouncementTier.Event ? clearForEvents : clearForPlaces))
            {
                HudNotifications.TakeAnnouncement();
                announcing = next; announcedAt = Time.unscaledTime; announcingSeen = false; announcingVisibleFrame = -1;
                foreach (var label in areaLabels) label.text = next.Text;
                areaBanner.EnableInClassList("landmark", next.Tier != AnnouncementTier.Region);
                areaBanner.EnableInClassList("event", next.Tier == AnnouncementTier.Event);
            }
            if (!announcing.HasValue) { SetVisible(areaBanner, false); return; }
            var tier = announcing.Value.Tier;
            float t = Time.unscaledTime - announcedAt, hold = Hold(tier);
            bool clear = tier == AnnouncementTier.Event ? clearForEvents : clearForPlaces;
            float alpha = !clear ? 0f
                : t < AnnounceIn ? t / AnnounceIn
                : t < AnnounceIn + hold ? 1f
                : 1f - (t - AnnounceIn - hold) / AnnounceOut;
            SetVisible(areaBanner, alpha > 0f);
            if (alpha > 0f) areaBanner.style.opacity = alpha;
            // Reported once it has really been drawn: visible here and still visible a frame later, so F2 pressed on the
            // banner's first visible frame (hidden in that frame's LateUpdate, before it renders) doesn't count (18 Nov).
            bool hudShown = root.panel != null && root.panel.visualTree.resolvedStyle.display != DisplayStyle.None;
            if (alpha <= 0f || !hudShown) announcingVisibleFrame = -1;
            else if (announcingVisibleFrame < 0) announcingVisibleFrame = Time.frameCount;
            else if (!announcingSeen && Time.frameCount > announcingVisibleFrame) { announcingSeen = true; HudNotifications.ReportShown(announcing.Value); }
        }

        // Corner cluster: health, then stamina (only with the always-visible setting; otherwise stamina is
        // the arc over the hero in combat), then one flask icon per charge.
        private void UpdateVitals()
        {
            bool always = HudSettings.AlwaysShowVitals;
            var health = player.Health;
            int maxHealth = health != null ? Mathf.Max(1, health.MaxHealth) : 1;
            float healthRatio = health != null ? (float)health.Health / maxHealth : 0f;
            // Very low but nonzero health never renders as an empty (dead-looking) bar.
            SetBar(healthBar, healthFill, maxHealth, healthRatio, health != null && health.Health > 0);
            SetVisible(staminaRow, always && stamina != null);
            if (always && stamina != null)
            {
                int track = SetBar(staminaBar, staminaFill, stamina.Maximum, stamina.Normalized, false);
                staminaDebt.style.width = Mathf.Round(Debt() * track) * HudPixel;
                staminaBar.EnableInClassList("rejected", stamina.WasSpendRejected);
                staminaBar.EnableInClassList("exhausted", stamina.IsExhausted);
            }
            UpdateFlasks();
            if (healthRatio < 0.999f || EncounterState.InCombat || !player.IsAlive) Reveal();
            SetVisible(vitals, always || Time.time < vitalsUntil);
        }

        // Sizes a framed bar to its maximum and fills it in whole art pixels; returns the track length.
        private int SetBar(VisualElement bar, VisualElement fill, float maximum, float ratio, bool keepSliver)
        {
            int track = Mathf.Max(4, Mathf.RoundToInt(maximum * barPixelsPerPoint));
            bar.style.width = (track + 2) * HudPixel;
            int filled = Mathf.RoundToInt(Mathf.Clamp01(ratio) * track);
            if (keepSliver && ratio > 0f) filled = Mathf.Max(1, filled);
            fill.style.width = filled * HudPixel;
            return track;
        }

        private float Debt() => stamina != null && stamina.IsExhausted ? -stamina.Current / Mathf.Max(1f, stamina.DeficitLimit) : 0f;

        private void UpdateFlasks()
        {
            int max = flask != null ? flask.MaxCharges : 0;
            SetVisible(flaskRow, max > 0);
            if (max == 0) return;
            if (flaskIcons.Count != max)
            {
                flaskRow.Clear(); flaskIcons.Clear();
                for (int i = 0; i < max; i++)
                {
                    var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("hud-icon"); icon.AddToClassList("flask-icon");
                    flaskRow.Add(icon); flaskIcons.Add(icon);
                }
            }
            for (int i = 0; i < max; i++) flaskIcons[i].EnableInClassList("empty", i >= flask.Charges);
            if (flask.IsDrinking) Reveal();
        }

        // Spatial stamina: an arc over the hero while in combat or while stamina is below full (so sprint
        // reserves read outside fights, playtest 22 Oct); red while in deficit, and its
        // outline flashes when an action is refused. Fades in and out (real time, so hit-stop and pause
        // don't freeze it) and keeps tracking the hero while it fades.
        private void UpdateStaminaArc(bool allowed)
        {
            if (stamina == null || arc == null) return;
            bool wanted = allowed && (EncounterState.InCombat || stamina.Normalized < 1f || stamina.IsExhausted);
            float fade = wanted ? arcFade.x : arcFade.y;
            arcAlpha = Mathf.MoveTowards(arcAlpha, wanted ? 1f : 0f, Time.unscaledDeltaTime / Mathf.Max(.01f, fade));
            staminaArc.Show(arcAlpha > 0f);
            if (arcAlpha <= 0f) return;
            staminaArc.Root.style.opacity = arcAlpha;
            arc.SetValue(stamina.Normalized, Debt(), stamina.WasSpendRejected);
        }

        // A soft red frame behind the HUD: a flash on damage and a heartbeat pulse at low health.
        // Real time, so it reads through hit-stop; scaled by the flash accessibility setting.
        private void BuildVignette()
        {
            const int width = 64, height = 36;
            vignetteTexture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                { name = "Hurt vignette", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                float dx = Mathf.Abs((x + .5f) / width * 2f - 1f), dy = Mathf.Abs((y + .5f) / height * 2f - 1f);
                float edge = Mathf.Max(dx, dy) * .7f + Mathf.Sqrt(dx * dx + dy * dy) * .3f;
                float alpha = Mathf.Pow(Mathf.Clamp01((edge - .55f) / .45f), 1.6f);
                pixels[y * width + x] = new Color32(150, 20, 16, (byte)(alpha * 255f));
            }
            vignetteTexture.SetPixels32(pixels);
            vignetteTexture.Apply(false, true);
            vignette = new VisualElement { name = "hurt-vignette", pickingMode = PickingMode.Ignore };
            vignette.style.position = Position.Absolute;
            vignette.style.left = vignette.style.right = vignette.style.top = vignette.style.bottom = 0;
            vignette.style.backgroundImage = new StyleBackground(vignetteTexture);
            vignette.style.opacity = 0f;
            root.Insert(0, vignette);
        }

        private void UpdateVignette(bool alive)
        {
            if (vignette == null) return;
            hurtAmount = Mathf.Max(0f, hurtAmount - Time.unscaledDeltaTime / hurtFade);
            var health = player.Health;
            float ratio = health != null && health.MaxHealth > 0 ? (float)health.Health / health.MaxHealth : 1f;
            float pulse = 0f, barBeat = 0f;
            if (alive && ratio < lowHealth)
            {
                // Two beats per period, like a heartbeat, stronger as health falls.
                float t = Mathf.Repeat(Time.unscaledTime / heartbeatPeriod, 1f);
                float beat = Mathf.Max(Mathf.Exp(-Mathf.Pow((t - .1f) / .06f, 2f)), .7f * Mathf.Exp(-Mathf.Pow((t - .3f) / .06f, 2f)));
                pulse = lowHealthPulse * (.5f + .5f * (1f - ratio / lowHealth)) * (.35f + .65f * beat);
                barBeat = beat > .35f ? Mathf.Clamp01(FeedbackSettings.FlashScale) : 0f;
            }
            // The bar flashes on the same beat, in a hard step to its brighter red, as bright as the flash setting.
            SetBarBeat(barBeat);
            float opacity = Mathf.Max(hurtAmount * hurtAmount * hurtFlash, pulse) * Mathf.Clamp01(FeedbackSettings.FlashScale);
            vignette.style.opacity = opacity;
        }

        // The health fill's resting colours are in GameHud.uss (.health-fill); the beat blends toward a brighter red.
        private static readonly Color BeatFill = new Color32(236, 96, 78, 255), BeatRim = new Color32(255, 176, 150, 255);
        private static readonly Color RestFill = new Color32(178, 72, 64, 255), RestRim = new Color32(214, 112, 96, 255);

        private void SetBarBeat(float strength)
        {
            if (healthFill == null) return;
            if (strength <= 0f)
            {
                healthFill.style.backgroundColor = StyleKeyword.Null;
                healthFill.style.borderTopColor = StyleKeyword.Null;
                return;
            }
            healthFill.style.backgroundColor = Color.Lerp(RestFill, BeatFill, strength);
            healthFill.style.borderTopColor = Color.Lerp(RestRim, BeatRim, strength);
        }

        private void UpdateWeaponAway(bool allowed)
        {
            var weapon = combat != null ? combat.Weapon : null;
            bool away = allowed && weapon != null && weapon.IsAway;
            SetVisible(weaponAway, away);
            if (!away) return;
            Glyphs(weaponAwayText, weapon.State == AxeState.Returning ? "Returning"
                : combat.CanRecall ? "{recall} Recall" : "Axe away");
        }

        private void UpdatePrompt(bool allowed)
        {
            Transform target = null; string verb = null;
            // Mirror the interaction selector exactly: pickups before fires, one at a time.
            bool hunted = false;
            if (allowed && interaction != null && !string.IsNullOrEmpty(interaction.Prompt))
            {
                if (interaction.NearbyPickup != null) { target = interaction.NearbyPickup.transform; verb = interaction.NearbyPickup.Prompt; }
                else if (interaction.Nearby != null)
                {
                    // Souls-style: the first interaction only lights the fire; resting is a separate one.
                    target = interaction.Nearby.transform;
                    verb = interaction.Nearby.IsDiscovered ? "Rest" : "Light Bonfire";
                    // An enemy hunting the hero refuses the rest: say why, with no key to press.
                    hunted = interaction.Nearby.IsDiscovered && interaction.Hunted;
                }
            }
            // A pickup with nothing to say (an open sign, which the same press closes) shows no prompt.
            if (string.IsNullOrEmpty(verb)) target = null;
            promptVisible = target != null;
            SetVisible(promptChip, promptVisible);
            if (target == null) { promptAnchor = null; return; }
            var fireView = interaction.NearbyPickup == null ? target.GetComponent<BonfireSpriteView>() : null;
            promptAnchor = fireView != null ? fireView.PromptPosition : target.position + Vector3.up * promptHeight;
            // The smaller heading face (user, 19 Nov: "reduce the "Rest" text size ... experiment with the header font").
            Glyphs(promptText, hunted ? "Enemies near" : "{interact} " + verb);
        }

        private void UpdateCharge(bool allowed)
        {
            var weapon = combat != null ? combat.Weapon : null;
            bool charging = allowed && weapon != null && weapon.State == AxeState.Charging;
            if (!charging) { charge.Show(false); return; }
            chargeFill.style.width = Length.Percent(weapon.Charge01 * 100f);
            chargeFill.EnableInClassList("ready", weapon.Charge01 >= 1f);
            charge.Show(true);
        }

        private void UpdateReceipts()
        {
            HudNotifications.Expire();
            if (receiptsVersion == HudNotifications.Version) return;
            receiptsVersion = HudNotifications.Version;
            receipts.Clear();
            foreach (var receipt in HudNotifications.Receipts)
            {
                var label = new Label(receipt.Text) { enableRichText = true, pickingMode = PickingMode.Ignore };
                label.AddToClassList("receipt");
                receipts.Add(label);
            }
        }

        private void UpdateHint(bool allowed)
        {
            bool show = allowed && !promptVisible && !string.IsNullOrEmpty(HudNotifications.Hint);
            var anchor = HudNotifications.HintWorldPosition;
            bool spatial = show && anchor.HasValue;
            // Keep the whole chip on screen; distant destinations use the single screen hint instead.
            if (spatial && Camera.main != null)
            {
                Vector3 viewport = Camera.main.WorldToViewportPoint(anchor.Value);
                spatial = viewport.z > 0 && viewport.x > .2f && viewport.x < .8f && viewport.y > .15f && viewport.y < .86f;
            }
            SetVisible(cueChip, spatial);
            cueAnchor = spatial ? anchor : null;
            SetVisible(hint, show && !spatial && !HudNotifications.HintSpatialOnly);
            HudNotifications.HintOnScreen = show && (spatial || !HudNotifications.HintSpatialOnly);
            if (!show) return;
            if (spatial)
            {
                // Beside its point, in the heading face like the interaction prompt (user, 23 Nov), controls as glyphs.
                Glyphs(tutorialText, HudNotifications.Hint);
                cueChip.EnableInClassList("completed", HudNotifications.HintCompleted);
            }
            hint.EnableInClassList("completed", HudNotifications.HintCompleted);
            Glyphs(hintText, HudNotifications.Hint);

        }

        // A sign being read: its words once, controls as glyphs, in a small box at the bottom centre; rebuilt when the
        // text or the device changes.
        private void UpdateSign(bool allowed)
        {
            string text = allowed ? HudNotifications.Sign : null;
            if (text == null) { SetVisible(signBox, false); return; }
            Glyphs(signBox, text);
            SetVisible(signBox, true);
        }

        // Lays out text with {tokens} as words and control glyphs, only when the text or the device changes.
        private readonly Dictionary<VisualElement, string> glyphsShown = new Dictionary<VisualElement, string>();
        private void Glyphs(VisualElement host, string text)
        {
            var input = RoadOfTheOldKing.Input.ActiveInput.UsingGamepad ? (RoadOfTheOldKing.Input.ActiveInput.PlayStationPad ? "ps|" : "pad|") : "key|";
            string key = input + text;
            if (glyphsShown.TryGetValue(host, out var shown) && shown == key) return;
            glyphsShown[host] = key;
            ControlGlyphs.Flow(host, text);
        }

        // Someone in the world speaking a short line (the trader's barks), over their head.
        private void UpdateSpeech(bool allowed)
        {
            bool show = allowed && HudNotifications.SpeechShowing;
            SetVisible(speechChip, show);
            if (show) speechText.text = HudNotifications.Speech;
        }

        private void BuildBossBar()
        {
            bossPanel = new VisualElement { name = "boss", pickingMode = PickingMode.Ignore };
            var column = new VisualElement { name = "boss-column", pickingMode = PickingMode.Ignore };
            bossName = new Label { name = "boss-name", pickingMode = PickingMode.Ignore };
            var frame = new VisualElement { name = "boss-bar", pickingMode = PickingMode.Ignore };
            frame.AddToClassList("pixel-bar");
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("bar-track"); track.AddToClassList("health-track");
            bossLag = new VisualElement { name = "boss-lag", pickingMode = PickingMode.Ignore };
            bossFill = new VisualElement { name = "boss-fill", pickingMode = PickingMode.Ignore };
            bossFill.AddToClassList("health-fill");
            track.Add(bossLag); track.Add(bossFill); frame.Add(track);
            column.Add(bossName); column.Add(frame); bossPanel.Add(column); root.Add(bossPanel);
            SetVisible(bossPanel, false);
        }

        private void UpdateBoss(bool allowed)
        {
            var engaged = RoadOfTheOldKing.Enemies.BossHealthBar.Engaged;
            if (engaged != null && engaged != boss)
            {
                boss = engaged; bossName.text = boss.BossName;
                bossShown = bossLagged = boss.Fraction; bossDefeatedAt = -1f;
            }
            // Gone, or back at rest after the player fell or left: no bar.
            if (boss == null || (engaged == null && boss.IsAlive)) { boss = null; SetVisible(bossPanel, false); return; }
            float now = Time.time, fraction = boss.Fraction;
            if (fraction < bossShown) { if (bossLagged <= bossShown) bossLagFrom = now; bossLagged = Mathf.Max(bossLagged, bossShown); }
            bossShown = fraction;
            if (bossLagged > bossShown && now - bossLagFrom >= BossLagHold) bossLagged = Mathf.Max(bossShown, bossLagged - BossLagRate * Time.deltaTime);
            if (bossLagged < bossShown) bossLagged = bossShown;
            if (!boss.IsAlive && bossDefeatedAt < 0f) bossDefeatedAt = now;
            bool showing = allowed && (bossDefeatedAt < 0f || now - bossDefeatedAt < BossDefeatHold + .6f);
            SetVisible(bossPanel, showing);
            if (!showing) return;
            bossPanel.style.opacity = bossDefeatedAt < 0f ? 1f : Mathf.Clamp01(1f - (now - bossDefeatedAt - BossDefeatHold) / .6f);
            // Whole UI pixels (2 reference px), like the corner vitals.
            bossFill.style.width = Mathf.Round(bossShown * BossBarWidth / HudPixel) * HudPixel;
            bossLag.style.width = Mathf.Round(bossLagged * BossBarWidth / HudPixel) * HudPixel;
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != display) element.style.display = display;
        }
    }
}
