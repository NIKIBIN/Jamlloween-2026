using HeyHeyThere.PSXCarnivalKit;
using Jamlloween.Core;
using Jamlloween.Progression;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Jamlloween.Roteiro
{
    /// <summary>
    /// The title screen, a short camera flight on its own camera:
    /// 1. It opens on the park's entrance sign (<see cref="pathStart"/> looking at <see cref="signTarget"/>), creeping in.
    /// 2. It drops to eye height and flies in a straight line through the gate towards Zatan's booth, picking up speed,
    ///    then brakes hard and stops at <see cref="pathEnd"/>, facing the booth (<see cref="lookTarget"/>).
    /// 3. A moment later the crystal ball lights up and lights Zatan; then the menu fades in:
    ///    Jogar, Configurações, Créditos, Sair. The sparks on the panel behind the booth run the whole time.
    /// Any key or click during the flight jumps to the end. Jogar fades to black, gives the view back to the player's
    /// camera, starts the story (ProgressionDirector.Begin, with the director's waitForBegin on) and fades back in.
    /// Drawn with IMGUI in the same VCR text style as the HUD.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        [Header("Cena")]
        [SerializeField] Camera menuCamera;
        [SerializeField] AudioListener menuListener;
        [SerializeField] Camera playerCamera;
        [SerializeField] AudioListener playerListener;
        [SerializeField] LevelWalker walker;
        [SerializeField] PlayerInteractor interactor;
        [Tooltip("HUD que some durante o menu (dica de controles, objetivos...). Volta no Jogar.")]
        [SerializeField] Behaviour[] hiddenDuringMenu = new Behaviour[0];
        [Tooltip("Com waitForBegin ligado: a história só começa no Jogar.")]
        [SerializeField] ProgressionDirector director;
        [Tooltip("A bola de cristal do Zatan: acende depois que a câmera para.")]
        [SerializeField] CrystalBallGlow crystalBall;
        [Tooltip("As faíscas do painel atrás da cabine: ligadas durante o menu.")]
        [SerializeField] ZatanPanelSparks panelSparks;
        [Tooltip("Luzes só do menu (o refletor da placa da entrada): StepBeacons com padrão Driven, acesos no menu e apagados no Jogar.")]
        [SerializeField] StepBeacon[] menuLights = new StepBeacon[0];
        [Tooltip("A trilha: o tema ambiente entra quando as opções aparecem e sai no Jogar.")]
        [SerializeField] MusicDirector music;

        [Header("Caminho da câmera")]
        [Tooltip("Onde a câmera começa, enquadrando a placa da entrada.")]
        [SerializeField] Transform pathStart;
        [Tooltip("O ponto da placa que o primeiro enquadramento olha.")]
        [SerializeField] Transform signTarget;
        [SerializeField] Transform pathEnd;
        [Tooltip("Ponto que a câmera olha no fim (a cabine do Zatan).")]
        [SerializeField] Transform lookTarget;
        [Tooltip("Quanto o primeiro enquadramento (a placa) dura antes de a câmera descer.")]
        [SerializeField, Min(0f)] float holdSeconds = 3f;
        [Tooltip("Velocidade lenta do começo, enquanto a placa está na tela (m/s).")]
        [SerializeField, Min(0f)] float creepSpeed = 0.2f;
        [Tooltip("Em quantos metros de voo a câmera desce da altura da placa para a altura dos olhos.")]
        [SerializeField, Min(0.5f)] float descendDistance = 6f;
        [SerializeField, Min(0.5f)] float maxSpeed = 6.5f;
        [Tooltip("Tempo para ganhar velocidade depois da placa.")]
        [SerializeField, Min(0.1f)] float accelSeconds = 4.5f;
        [Tooltip("Tempo da freada final, da velocidade máxima até parar.")]
        [SerializeField, Min(0.1f)] float brakeSeconds = 1.1f;

        [Header("Chegada")]
        [Tooltip("Depois de parar: quando a bola de cristal acende.")]
        [SerializeField, Min(0f)] float ballDelay = 0.9f;
        [Tooltip("Depois de parar: quando o menu aparece.")]
        [SerializeField, Min(0f)] float menuDelay = 2.4f;

        [Header("Menu")]
        [SerializeField] string title = "The Amazing World of Zatan";
        [SerializeField, Min(0.05f)] float menuFadeIn = 1.5f;
        [SerializeField, Min(0.05f)] float playFadeOut = 1.4f;
        [Tooltip("Depois do Jogar: o preto some e o som volta aos poucos.")]
        [SerializeField, Min(0.05f)] float gameFadeIn = 2.5f;
        [SerializeField, TextArea(4, 12)] string credits =
            "Giovanna Moraes\nArtista 3D / 2D\n\nPaulo Reis\nDesenvolvedor\n\nGabriel Antunes de Souza\nSound Designer / Compositor\n\nGabriel Nishida\nDiretor\n\nJamlloween 2026\nLiga Acadêmica de Jogo (LAG), Belas Artes\n\nAssets: PSX Carnival Kit";

        enum Page { Flying, Arrived, Main, Settings, Credits, Leaving, Entering }

        Page page = Page.Flying;
        float clock, menuShownAt, leaveStart, enterStart, arrivedAt;
        float baseMouse;
        float travelled, speed, length, holdEndDistance = -1f;
        bool skipped;

        void Awake()
        {
            if (menuCamera == null) throw new MissingReferenceException(nameof(menuCamera));
            if (menuListener == null) throw new MissingReferenceException(nameof(menuListener));
            if (playerCamera == null) throw new MissingReferenceException(nameof(playerCamera));
            if (playerListener == null) throw new MissingReferenceException(nameof(playerListener));
            if (walker == null) throw new MissingReferenceException(nameof(walker));
            if (interactor == null) throw new MissingReferenceException(nameof(interactor));
            for (int i = 0; i < hiddenDuringMenu.Length; i++)
                if (hiddenDuringMenu[i] == null) throw new MissingReferenceException($"{nameof(hiddenDuringMenu)}[{i}]");
            if (director == null) throw new MissingReferenceException(nameof(director));
            if (crystalBall == null) throw new MissingReferenceException(nameof(crystalBall));
            if (panelSparks == null) throw new MissingReferenceException(nameof(panelSparks));
            for (int i = 0; i < menuLights.Length; i++)
                if (menuLights[i] == null) throw new MissingReferenceException($"{nameof(menuLights)}[{i}]");
            if (music == null) throw new MissingReferenceException(nameof(music));
            if (pathStart == null) throw new MissingReferenceException(nameof(pathStart));
            if (signTarget == null) throw new MissingReferenceException(nameof(signTarget));
            if (pathEnd == null) throw new MissingReferenceException(nameof(pathEnd));
            if (lookTarget == null) throw new MissingReferenceException(nameof(lookTarget));

            baseMouse = walker.mouse;
            Vector3 flat = pathEnd.position - pathStart.position;
            flat.y = 0f;
            length = flat.magnitude;

            menuCamera.enabled = true;
            menuListener.enabled = true;
            playerCamera.enabled = false;
            playerListener.enabled = false;
            Place(0f);
        }

        void Start()
        {
            // Depois dos Awake/OnEnable da cena: no menu o jogador fica parado, o HUD some, o mundo toca e o mouse é livre.
            walker.enabled = false;
            interactor.enabled = false;
            foreach (Behaviour b in hiddenDuringMenu) b.enabled = false;
            panelSparks.ForceActive = true;
            foreach (StepBeacon l in menuLights) l.DrivenLevel = 1f;
            crystalBall.Snap(false);
            crystalBall.Prepare();   // o mapa de sombra da bola sai agora, junto com a carga da cena, e não na hora em que ela acende
            AudioListener.volume = GameSettings.MasterVolume;
            ShowCursor(true);
        }

        void Update()
        {
            // Limitado: o primeiro frame depois de carregar a cena pode durar segundos e pularia o caminho.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            clock += dt;
            switch (page)
            {
                case Page.Flying:
                    if (AnyKeyPressed()) Skip();
                    else Fly(dt);
                    Place(travelled);
                    if (travelled >= length)
                    {
                        page = Page.Arrived;
                        arrivedAt = clock;
                    }
                    break;
                case Page.Arrived:
                    if (AnyKeyPressed()) Skip();
                    if (skipped) { ShowOptions(); break; }
                    if (!crystalBall.IsOn && clock - arrivedAt >= ballDelay) crystalBall.TurnOn();
                    if (clock - arrivedAt >= menuDelay) ShowOptions();
                    break;
                case Page.Settings:
                case Page.Credits:
                    if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Back();
                    break;
                case Page.Leaving:
                    float k = Mathf.Clamp01((clock - leaveStart) / playFadeOut);
                    AudioListener.volume = (1f - k) * GameSettings.MasterVolume;
                    if (k >= 1f) HandOver();
                    break;
                case Page.Entering:
                    float e = Mathf.Clamp01((clock - enterStart) / gameFadeIn);
                    AudioListener.volume = e * GameSettings.MasterVolume;
                    if (e >= 1f) enabled = false;
                    break;
            }
        }

        /// <summary>A key or click during the flight: straight to the end, the ball lit and the menu up.</summary>
        void Skip()
        {
            skipped = true;
            travelled = length;
            if (holdEndDistance < 0f) holdEndDistance = 0f;
            crystalBall.Snap(true);
        }

        /// <summary>
        /// The speed along the path: a slow creep while the sign is on screen, then it picks up speed (eased in) up to
        /// maxSpeed, and brakes at a constant rate at the end so it stops right at pathEnd.
        /// </summary>
        void Fly(float dt)
        {
            float target;
            if (clock < holdSeconds) target = creepSpeed * Mathf.SmoothStep(0f, 1f, clock / 1.2f);
            else
            {
                if (holdEndDistance < 0f) holdEndDistance = travelled;
                target = Mathf.Lerp(creepSpeed, maxSpeed, Mathf.SmoothStep(0f, 1f, (clock - holdSeconds) / accelSeconds));
            }
            float brake = maxSpeed / brakeSeconds;                       // desaceleração (m/s²)
            float remaining = length - travelled;
            float stopping = Mathf.Sqrt(2f * brake * Mathf.Max(0f, remaining));   // a maior velocidade que ainda para a tempo
            speed = Mathf.Min(target, stopping);
            travelled = remaining < 0.01f ? length : Mathf.Min(length, travelled + Mathf.Max(speed, 0.05f) * dt);
        }

        /// <summary>
        /// The camera after 'distance' metres: in a straight line (seen from above) from pathStart to pathEnd. It drops from
        /// the sign's height to pathEnd's height over the first descendDistance metres after the hold, and its view turns
        /// from the sign to the booth as it drops.
        /// </summary>
        void Place(float distance)
        {
            Vector3 a = pathStart.position, b = pathEnd.position;
            float t = length > 0f ? Mathf.Clamp01(distance / length) : 1f;
            Vector3 pos = Vector3.Lerp(new Vector3(a.x, 0f, a.z), new Vector3(b.x, 0f, b.z), t);
            float flown = holdEndDistance < 0f ? 0f : Mathf.Max(0f, distance - holdEndDistance);
            float down = Mathf.SmoothStep(0f, 1f, flown / descendDistance);
            pos.y = Mathf.Lerp(a.y, b.y, down);
            Vector3 look = Vector3.Lerp(signTarget.position, lookTarget.position, Mathf.SmoothStep(0f, 1f, flown / (descendDistance * 1.4f)));
            // Perto do fim, olha direto para a cabine.
            if (t >= 1f) look = lookTarget.position;
            menuCamera.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
        }

        /// <summary>Os botões do menu (públicos para testes e para quem quiser ligar por evento).</summary>
        public void OpenSettings() { if (IsShowingMenu) page = Page.Settings; }
        public void OpenCredits() { if (IsShowingMenu) page = Page.Credits; }
        public void Back() { if (IsShowingMenu) page = Page.Main; }
        public bool IsShowingMenu => page == Page.Main || page == Page.Settings || page == Page.Credits;

        void ShowOptions()
        {
            page = Page.Main;
            menuShownAt = clock;
            music.MenuShown();
        }

        public void Play()
        {
            if (!IsShowingMenu) return;
            page = Page.Leaving;
            music.MenuClosed();
            leaveStart = clock;
            ShowCursor(false);
        }

        /// <summary>The screen is black: the player's camera takes over, the player gets control and the story starts.</summary>
        void HandOver()
        {
            walker.mouse = baseMouse * GameSettings.MouseSensitivity;
            AudioListener.volume = 0f;
            playerCamera.enabled = true;
            playerListener.enabled = true;
            menuCamera.enabled = false;
            menuListener.enabled = false;
            foreach (Behaviour b in hiddenDuringMenu) b.enabled = true;
            panelSparks.ForceActive = false;
            foreach (StepBeacon l in menuLights) l.DrivenLevel = 0f;
            crystalBall.Snap(false);
            walker.enabled = true;
            interactor.enabled = true;
            director.Begin();
            page = Page.Entering;
            enterStart = clock;
        }

        static void ShowCursor(bool show)
        {
            Cursor.lockState = show ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = show;
        }

        static bool AnyKeyPressed()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.anyKey.wasPressedThisFrame) return true;
            Mouse mouse = Mouse.current;
            return mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame);
        }

        // ---------------------------------------------------------------- desenho

        void OnGUI()
        {
            GUI.depth = -1000;
            float w = Screen.width, h = Screen.height, s = UIStyle.Scale;

            if (page == Page.Leaving)
            {
                float k = Mathf.SmoothStep(0f, 1f, (clock - leaveStart) / playFadeOut);
                UIStyle.Fill(new Rect(0f, 0f, w, h), new Color(0f, 0f, 0f, k));
                return;
            }
            if (page == Page.Entering)
            {
                float k = 1f - Mathf.SmoothStep(0f, 1f, (clock - enterStart) / gameFadeIn);
                UIStyle.Fill(new Rect(0f, 0f, w, h), new Color(0f, 0f, 0f, k));
                return;
            }
            if (page == Page.Flying || page == Page.Arrived) return;

            float a = Mathf.SmoothStep(0f, 1f, (clock - menuShownAt) / menuFadeIn);
            // Escurece a esquerda em degradê para o texto ler bem sobre a cena, sem uma borda dura.
            const int bands = 24;
            for (int i = 0; i < bands; i++)
            {
                float bx = w * 0.55f * i / bands;
                UIStyle.Fill(new Rect(bx, 0f, w * 0.55f / bands + 1f, h), new Color(0f, 0f, 0f, 0.5f * a * (1f - (float)i / bands)));
            }

            float x = w * 0.07f, colW = w * 0.32f;
            UIStyle.OsdText(new Rect(x, h * 0.16f, w * 0.6f, 110f * s), title, TitleStyle(), a);

            float y = h * 0.42f, lineH = 46f * s;
            switch (page)
            {
                case Page.Main:
                    if (Button(new Rect(x, y, colW, lineH), "Jogar", a)) Play();
                    if (Button(new Rect(x, y += lineH, colW, lineH), "Configurações", a)) OpenSettings();
                    if (Button(new Rect(x, y += lineH, colW, lineH), "Créditos", a)) OpenCredits();
#if !UNITY_WEBGL
                    if (Button(new Rect(x, y += lineH, colW, lineH), "Sair", a)) Quit();
#endif
                    break;

                case Page.Settings:
                    GameSettings.MasterVolume = Slider(new Rect(x, y, colW, lineH * 1.6f), "Volume", GameSettings.MasterVolume, 0f, 1f,
                        Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + "%", a);
                    AudioListener.volume = GameSettings.MasterVolume;
                    y += lineH * 1.8f;
                    GameSettings.MouseSensitivity = Slider(new Rect(x, y, colW, lineH * 1.6f), "Sensibilidade do mouse", GameSettings.MouseSensitivity,
                        GameSettings.MinMouse, GameSettings.MaxMouse, GameSettings.MouseSensitivity.ToString("0.00") + "x", a);
                    y += lineH * 2.2f;
                    if (Button(new Rect(x, y, colW, lineH), "Voltar", a)) Back();
                    break;

                case Page.Credits:
                    GUIStyle cs = LeftStyle(16);
                    float ch = cs.CalcHeight(new GUIContent(credits), colW);
                    float cy = Mathf.Min(y - 20f * s, h - ch - lineH * 2f);
                    UIStyle.OsdText(new Rect(x, cy, colW, ch), credits, cs, a);
                    if (Button(new Rect(x, cy + ch + 16f * s, colW, lineH), "Voltar", a)) Back();
                    break;
            }
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>Text that brightens and gets a "›" when the mouse is over it; true on click.</summary>
        static bool Button(Rect r, string label, float alpha)
        {
            bool over = r.Contains(Event.current.mousePosition);
            GUIStyle st = LeftStyle(26);
            UIStyle.OsdText(r, over ? "› " + label : "  " + label, st, alpha * (over ? 1f : 0.7f));
            return alpha > 0.5f && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        static float Slider(Rect r, string label, float value, float min, float max, string shown, float alpha)
        {
            float half = r.height * 0.5f;
            UIStyle.OsdText(new Rect(r.x, r.y, r.width, half), label + ": " + shown, LeftStyle(20), alpha);
            Rect bar = new Rect(r.x + 8f, r.y + half + half * 0.35f, r.width * 0.85f, half * 0.3f);
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            float v = GUI.HorizontalSlider(bar, value, min, max);
            GUI.color = old;
            return v;
        }

        static GUIStyle _title, _left16, _left20, _left26;
        static float _scale = -1f;

        static GUIStyle TitleStyle()
        {
            Refresh();
            return _title ??= Make(40);
        }

        static GUIStyle LeftStyle(int size)
        {
            Refresh();
            return size switch
            {
                16 => _left16 ??= Make(16),
                20 => _left20 ??= Make(20),
                _ => _left26 ??= Make(26),
            };
        }

        static void Refresh()
        {
            if (Mathf.Approximately(_scale, UIStyle.Scale)) return;
            _scale = UIStyle.Scale;
            _title = _left16 = _left20 = _left26 = null;
        }

        static GUIStyle Make(int size)
        {
            var st = new GUIStyle(UIStyle.Label) { fontSize = Mathf.RoundToInt(size * UIStyle.Scale), alignment = TextAnchor.MiddleLeft };
            if (size == 16) st.alignment = TextAnchor.UpperLeft;
            return st;
        }
    }
}
