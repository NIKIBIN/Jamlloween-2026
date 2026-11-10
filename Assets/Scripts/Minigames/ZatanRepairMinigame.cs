using Jamlloween.Core;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

/// <summary>
/// Conserto do Zatan: o painel nas costas do animatronico (pneumatico, anos 80).
///  1. Abrir o painel: arrastar a tampa para fora (encaixe por pressao: precisa de um puxao firme).
///  2. Limpar: pegar a estopa e esfregar (arrastar em vai-e-vem) sobre o mostrador e a engrenagem.
///  3. Reconectar o ar: arrastar a mangueira ate a valvula (encaixa com snap).
///  4. Ligar a chave geral (clique). O compressor liga e respira. Depois de ligada, a chave pode ser
///     virada para OFF e ON a vontade: ela muda so visualmente e o compressor continua funcionando.
///  5. Girar: a manivela ja comeca encaixada no eixo (crankStartsOnAxle); segurar e arrastar em circulo (sentido horario).
///     Fica mais pesado perto do fim, e a respiracao e os cliques aceleram.
///  6. Vazamentos de gas: em angulos configuraveis, uma junta vaza gas (chiado e jato branco) e a manivela trava
///     ate o jogador vedar a junta: arrastar o rolo de fita em vai-e-vem sobre ela.
///  7. Zero: a engrenagem trava com um clique, o motor segue funcionando e o minigame termina logo.
/// No fim, um susto curto (headScare): a camera sobe rapido do painel para a altura dos olhos, atras da cabine, e a
/// cabeca do Zatan gira 180 graus de uma vez para encarar o jogador pela janela de tras. Logo depois a energia cai.
///
/// Sem HUD: tudo vem do proprio painel. Posicoes no espaco local deste transform, que olha para +Z
/// (a frente do painel fica em -Z). O progresso fica nos campos do componente, entao sair no meio nao reseta nada.
/// O jogo nao pausa: o compressor e o vazamento continuam enquanto o jogador esta fora.
/// </summary>
public class ZatanRepairMinigame : Minigame
{
    enum Drag { None, Cover, Rag, Hose, CrankCarry, CrankTurn, Tape }

    [System.Serializable]
    public class GasLeak
    {
        [Tooltip("Angulo da cabeca (graus, 0 a 180) em que a manivela trava.")]
        [Range(1f, 179f)] public float angle = 60f;
        [Tooltip("Sem uso desde que a fita veda sozinha (animacao). Fica para nao perder o valor serializado.")]
        public float scrubDistance = 0.3f;
        [Tooltip("A junta que vaza (ZatanScrubArea com seal ligado). Quando o rolo encosta nela, a fita se aplica sozinha.")]
        public ZatanScrubArea joint;
        [Tooltip("Jato de gas que sai da junta enquanto ela vaza. Enfraquece conforme a fita cobre a junta.")]
        [FormerlySerializedAs("smoke")] public ParticleSystem gas;
        [HideInInspector] public bool done;
    }

    const float TotalAngle = 180f;
    const float GearRatio = 2f;           // a engrenagem gira o dobro da cabeca
    const float CoverLiftZ = -0.2f;      // altura (z) em que a tampa flutua enquanto e carregada
    const float RagZ = -0.11f, HoseZ = -0.09f, CrankZ = -0.1f, TapeZ = -0.11f;
    const float RagRadius = 0.025f;

    [Header("Tampa")]
    [SerializeField] ZatanRepairPart cover;
    [SerializeField] Transform coverAnchor;
    [Tooltip("Onde a tampa descansa depois de tirada.")]
    [SerializeField] Transform coverRest;
    [SerializeField] float coverOpenDistance = 0.04f;

    [Header("Limpeza")]
    [SerializeField] ZatanRepairPart rag;
    [Tooltip("Onde a estopa fica presa na lateral do painel.")]
    [SerializeField] Transform ragHome;
    [SerializeField] ZatanScrubArea dialTar;
    [SerializeField] ZatanScrubArea gearTar;
    [Tooltip("Distancia (m) de estopa necessaria para limpar o mostrador.")]
    [SerializeField] float dialScrubDistance = 0.7f;
    [Tooltip("Distancia (m) de estopa necessaria para limpar a engrenagem do pescoco.")]
    [SerializeField] float gearScrubDistance = 0.7f;

    [Header("Fita (vazamentos de gas)")]
    [SerializeField] ZatanRepairPart tape;
    [Tooltip("Onde o rolo de fita fica preso na lateral do painel.")]
    [SerializeField] Transform tapeHome;
    [Tooltip("Segundos da animacao da fita se desenrolando sobre o vazamento.")]
    [SerializeField, Range(0.2f, 2f)] float tapeApplySeconds = 0.8f;
    [Tooltip("Segundos da volta do rolo de fita para o lugar dele.")]
    [SerializeField, Range(0.1f, 1f)] float tapeReturnSeconds = 0.4f;
    [Tooltip("Vazao maxima (particulas por segundo) do jato de gas de um vazamento aberto.")]
    [SerializeField] float gasMaxRate = 40f;
    [Tooltip("Vapor estourando quando um vazamento abre (o cano que estoura). Vazio = sem.")]
    [SerializeField] AudioClip steamBurstClip;
    [SerializeField, Range(0f, 1f)] float steamBurstVolume = 0.9f;

    [Header("Ar")]
    [SerializeField] ZatanRepairPart hose;
    [SerializeField] LineRenderer hoseLine;
    [Tooltip("Ponta fixa da mangueira.")]
    [SerializeField] Transform hoseAnchor;
    [Tooltip("Onde a ponta solta da mangueira fica antes de ser encaixada.")]
    [SerializeField] Transform hoseRest;
    [Tooltip("Onde a ponta da mangueira encaixa, na valvula.")]
    [SerializeField] Transform valveSocket;
    [SerializeField] float hoseSnapDistance = 0.07f;
    [SerializeField] float hoseSag = 0.07f;
    [Tooltip("Marcador visivel do bocal da valvula. Pulsa em destaque enquanto a mangueira esta na mao.")]
    [SerializeField] Renderer[] socketMarker;

    [Header("Chave geral")]
    [SerializeField] ZatanRepairPart mainSwitch;
    [Tooltip("Alavanca da chave (pivo na base, barra para +Y). Vira em torno do X local, como a alavanca do quadro de fusiveis: para baixo = OFF, para cima = ON, passando pela frente do painel.")]
    [SerializeField] Transform switchLever;
    [Tooltip("Tempo da alavanca virando de uma ponta a outra (um clique).")]
    [SerializeField] float switchThrowSeconds = 0.22f;
    [SerializeField] Renderer[] lamps;
    [SerializeField] Material[] lampOnMaterials;
    [SerializeField] Material lampOffMaterial;
    [Tooltip("Raio do barulho do clunk da chave, ouvido por quem escuta o NoiseSystem (0 = silencioso).")]
    [SerializeField] float clunkNoiseRadius = 12f;

    [Header("Mostrador e engrenagem")]
    [Tooltip("Ponteiro do mostrador. Gira em Z: aponta para a esquerda em 0 graus reais e para a direita em 180 (onde a marca '0' foi refeita a mao).")]
    [SerializeField] Transform pointer;
    [SerializeField] Transform gearVisual;

    [Header("Maquina viva (so visual)")]
    [Tooltip("Haste do pistao. Sobe e desce no ritmo da respiracao.")]
    [SerializeField] Transform pistonRod;
    [SerializeField] float pistonStroke = 0.06f;
    [Tooltip("Ponteiro do manometro. Gira em Z e treme; treme mais conforme a manivela avanca.")]
    [SerializeField] Transform gaugeNeedle;
    [Tooltip("Graus do ponteiro do manometro em pressao zero e maxima.")]
    [SerializeField] Vector2 gaugeRange = new Vector2(125f, -125f);
    [Tooltip("Jatos de vapor (nas juntas). A vazao segue a respiracao e acelera com o angulo.")]
    [SerializeField] ParticleSystem[] steamJets;
    [SerializeField] float steamMaxRate = 16f;

    [Header("Manivela")]
    [SerializeField] ZatanRepairPart crank;
    [SerializeField] Transform crankHome;
    [Tooltip("Eixo da engrenagem, onde a manivela encaixa.")]
    [SerializeField] Transform axleSlot;
    [SerializeField] float crankSnapDistance = 0.08f;
    [Tooltip("A manivela ja comeca encaixada no eixo: o jogador so precisa girar.")]
    [SerializeField] bool crankStartsOnAxle = true;

    [Header("Giro")]
    [Tooltip("Graus de cabeca por volta completa do mouse, no comeco (sem peso).")]
    [SerializeField] float degreesPerTurn = 75f;
    [Tooltip("Peso da manivela: multiplicador de degreesPerTurn (eixo X = progresso 0 a 1 ate o zero). Valores menores = mais pesado.")]
    [SerializeField] AnimationCurve weightCurve = new AnimationCurve(
        new Keyframe(0f, 1f), new Keyframe(0.6f, 0.65f), new Keyframe(1f, 0.18f));
    [Tooltip("Piso do multiplicador, para o fim do giro sempre ser alcancavel.")]
    [SerializeField, Range(0.01f, 0.5f)] float minWeight = 0.05f;

    [Header("Vazamentos de gas (travas)")]
    [Tooltip("Em ordem crescente de angulo. A ultima parte do giro (depois do ultimo vazamento) nao trava.")]
    [SerializeField] GasLeak[] locks =
    {
        new GasLeak { angle = 60f, scrubDistance = 0.25f },
        new GasLeak { angle = 120f, scrubDistance = 0.9f },
    };

    [Header("Cabeca e fim")]
    [Tooltip("Pivo da cabeca do Zatan (na cena: CabecaRigida, a cabeca do rig congelada em malha rigida, porque a do rig deforma ao girar). Vazio = procura um filho chamado 'Head'. A manivela nao gira a cabeca: ela so gira no susto.")]
    [SerializeField] Transform headPivot;
    [Tooltip("Pausa (s) entre a engrenagem travar no zero e devolver o controle ao jogador.")]
    [SerializeField, Range(0f, 2f)] float finishDelay = 0.8f;
    [Tooltip("Depois do zero o motor segue funcionando (compressor, pistao, manometro, vapor e luzes).")]
    [SerializeField] bool machineRunsAfterFinish = true;
    [Tooltip("Ritmo do motor depois do zero, de 0 (devagar, como no comeco do giro) a 1 (como no fim do giro).")]
    [SerializeField, Range(0f, 1f)] float finishedSpeed01 = 0.3f;
    [Tooltip("Volume do compressor depois do zero, como fracao do volume normal.")]
    [SerializeField, Range(0f, 1f)] float finishedVolume = 0.5f;

    [Header("Susto da cabeca (fim do conserto)")]
    [Tooltip("No zero, a camera sobe para a vista do jogador em pe, atras da cabine, e a cabeca do Zatan gira de uma vez para encarar o jogador.")]
    [SerializeField] bool headScare = true;
    [Tooltip("Distancia (m, no chao) entre a cabeca do Zatan e o ponto onde o jogador fica em pe, atras da cabine.")]
    [SerializeField] float scareStandBack = 1.3f;
    [Tooltip("Zoom leve no susto (campo de visao, graus), feito durante a subida da camera. 0 = sem zoom.")]
    [SerializeField, Range(0f, 90f)] float scareFov = 50f;
    [Tooltip("Espera entre a engrenagem travar no zero e a camera subir.")]
    [SerializeField] float scareStartDelay = 0.03f;
    [Tooltip("Tempo da camera subindo do painel. Rapido, como o jogador se levantando: nao pode criar expectativa.")]
    [SerializeField] float scareCameraMove = 0.18f;
    [Tooltip("Pausa entre a camera chegar e a cabeca girar.")]
    [SerializeField] float scareCalm = 0.03f;
    [Tooltip("Silencio (o compressor para) antes do giro. 0 = a maquina para no mesmo instante do giro.")]
    [SerializeField] float scareHush = 0f;
    [Tooltip("Duracao do giro da cabeca. Curto = susto.")]
    [SerializeField, Range(0.05f, 0.6f)] float scareSnapTime = 0.15f;
    [Tooltip("Quanto tempo ele fica encarando antes da energia cair e o jogador ser solto. So o bastante para ver o giro.")]
    [SerializeField] float scareStare = 0.35f;
    [Tooltip("Engrenagem disparando e o CLAC da cabeca travando.")]
    [SerializeField] AudioClip scareSnapClip;
    [SerializeField, Range(0f, 1f)] float scareSnapVolume = 1f;
    [Tooltip("Tique-taque em loop que começa quando a cabeça começa a girar e some depois que a energia cai. Vazio = sem.")]
    [SerializeField] AudioClip scareTickLoop;
    [SerializeField, Range(0f, 1f)] float scareTickVolume = 0.6f;
    [Tooltip("Quanto o tique-taque leva para sumir depois que o jogador é solto (s).")]
    [SerializeField, Min(0.05f)] float scareTickFade = 1.8f;
    [Tooltip("Graus que a cabeca anda em cada clique, na parte lenta do giro.")]
    [SerializeField, Min(0.5f)] float scareClickDegrees = 7f;
    [Tooltip("Pausa entre um clique e o proximo (s, minimo e maximo).")]
    [SerializeField] Vector2 scareClickInterval = new Vector2(0.22f, 0.34f);
    [Tooltip("Fracao do giro feita clique a clique (0.5 = ate a metade); o resto vira de uma vez.")]
    [SerializeField, Range(0.1f, 0.9f)] float scareClickPortion = 0.5f;
    [Tooltip("Som de jumpscare no giro rapido. Vazio = sem.")]
    [SerializeField] AudioClip scareJumpscareClip;
    [SerializeField, Range(0f, 1f)] float scareJumpscareVolume = 1f;
    [Tooltip("Segundos pulados do comeco do som de jumpscare (o arquivo comeca quase em silencio).")]
    [SerializeField, Min(0f)] float scareJumpscareStartTime = 0.04f;
    [Tooltip("Do comeco do giro rapido ate a energia cair (s).")]
    [SerializeField, Min(0.2f)] float scarePowerCutDelay = 1f;
    [Tooltip("Golpe tocado (baixo) no instante em que a cabeça termina de girar. Vazio = sem.")]
    [SerializeField] AudioClip scareStingClip;
    [SerializeField, Range(0f, 1f)] float scareStingVolume = 0.5f;

    [SerializeField] ZatanRepairAudio repairAudio;
    [SerializeField] Color hoverColor = new Color(1f, 0.85f, 0.2f);

    [Header("Eventos")]
    [Tooltip("A engrenagem travou no zero. Logo depois o minigame termina (onCompleted).")]
    public UnityEvent onZeroReached;

    // --- estado do conserto (persiste ao sair) ---
    Vector3 pistonRest;
    bool coverOff, hoseConnected, compressorOn, switchVisualOn, crankOnAxle, zeroReached, finished, poweredDown;
    float headAngle, crankVisual;
    int activeLock = -1;

    // --- arrasto ---
    Drag drag;
    ZatanRepairPart hovered;
    ZatanRepairPart[] parts;
    Vector3 grabOffset, dragStart;
    float prevMouseAngle, effortLevel, scrubLevel, switchT;   // switchT: 0 = OFF (para baixo), 1 = ON (para cima)
    Coroutine coverGlide, ragGlide, hoseGlide, crankGlide, tapeGlide, tapeApply;
    ZatanScrubArea tapingArea;
    readonly List<ZatanScrubArea> areas = new List<ZatanScrubArea>();

    // --- cabeca ---
    Quaternion headRestLocal;
    bool headResolved, hushed;
    bool releasedEarly;   // solto depois do susto, antes da energia cair: nao entra de novo nesse segundo
    float headYaw;   // giro da cabeca em torno da vertical (graus), aplicado depois do Animator

    public ZatanRepairPart Hovered => hovered;
    public bool PanelOpen => coverOff;
    public bool HoseConnected => hoseConnected;
    public bool CompressorOn => compressorOn;
    /// <summary>Angulo real da cabeca, de 0 a 180.</summary>
    public float HeadAngle => headAngle;
    public bool ZeroReached => zeroReached;

    protected override bool PlayerCanExit => !zeroReached;

    void OnValidate()
    {
        degreesPerTurn = Mathf.Max(1f, degreesPerTurn);
    }

    protected override void Awake()
    {
        base.Awake();
        if (dialTar != null) { dialTar.RequiredDistance = dialScrubDistance; areas.Add(dialTar); }
        if (gearTar != null) { gearTar.RequiredDistance = gearScrubDistance; areas.Add(gearTar); }
        if (locks != null)
        {
            System.Array.Sort(locks, (a, b) => a.angle.CompareTo(b.angle));
            foreach (var l in locks)
            {
                if (l.joint == null) continue;
                l.joint.RequiredDistance = l.scrubDistance;
                areas.Add(l.joint);
            }
            foreach (var l in locks) if (l.gas != null) l.gas.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        if (pistonRod != null) pistonRest = pistonRod.localPosition;
        parts = GetComponentsInChildren<ZatanRepairPart>(true);
        if (crankStartsOnAxle && crank != null && axleSlot != null)
        {
            crankOnAxle = true;
            crank.transform.localPosition = axleSlot.localPosition;
            crank.transform.localRotation = Quaternion.Euler(0f, 0f, -crankVisual);
        }
        SetLamps(false);
        ApplyAngle();
        ApplySwitch(true);
    }

    protected override void OnBegin(PlayerInteractor interactor) => ResolveHead();

    // No segundo entre o jogador ser solto e a energia cair, o painel nao abre de novo.
    protected override string MissingRequirementText(PlayerInteractor interactor) => releasedEarly ? "..." : null;

    // =================================================================
    // Regras: o que pode ser usado agora
    // =================================================================

    bool CanUse(ZatanRepairPart p)
    {
        if (zeroReached) return false;
        switch (p.kind)
        {
            case ZatanRepairPart.Kind.Cover: return !coverOff;
            case ZatanRepairPart.Kind.Rag: return coverOff;
            case ZatanRepairPart.Kind.Hose: return coverOff && DialClean && GearClean && !hoseConnected;
            case ZatanRepairPart.Kind.Switch: return hoseConnected && !compressorOn;   // ligou, fica ligada: nao da para desligar de novo
            case ZatanRepairPart.Kind.Crank: return compressorOn;
            case ZatanRepairPart.Kind.Tape: return activeLock >= 0 && tapeApply == null;   // so com um vazamento aberto
        }
        return false;
    }

    bool DialClean => dialTar == null || dialTar.IsClean;
    bool GearClean => gearTar == null || gearTar.IsClean;

    // =================================================================
    // Loop
    // =================================================================

    // Som, mangueira, chave e luzes seguem o estado mesmo com o jogador fora do minigame.
    void LateUpdate()
    {
        ApplyHead();
        DrawHose();
        if (switchLever != null && !Mathf.Approximately(switchT, SwitchTarget))
        {
            switchT = Mathf.MoveTowards(switchT, SwitchTarget, Time.deltaTime / Mathf.Max(0.01f, switchThrowSeconds));
            ApplySwitch(false);
        }

        AnimateMachine();
        PulseSocket();
        PulseTape();

        // O gas chia e sai em jato enquanto vaza; enfraquece conforme a fita cobre a junta.
        float leak = activeLock >= 0 ? (locks[activeLock].joint != null ? locks[activeLock].joint.Coverage : 1f) : 0f;
        if (activeLock >= 0 && locks[activeLock].gas != null)
        {
            var em = locks[activeLock].gas.emission;
            em.rateOverTime = gasMaxRate * Mathf.Lerp(0.15f, 1f, leak);
        }

        if (repairAudio == null) return;
        repairAudio.SetCompressor(MotorRunning, MotorSpeed01, finished ? finishedVolume : 1f);
        repairAudio.SetEffort(drag == Drag.CrankTurn ? effortLevel : 0f, headAngle / TotalAngle);
        repairAudio.SetLeak(leak);
        repairAudio.SetScrub(drag == Drag.Rag ? scrubLevel : 0f);
        repairAudio.SetTape(tapeApply != null ? 1f : 0f);
    }

    // Depois do zero o motor segue no ritmo de funcionamento (finished) ou para, conforme machineRunsAfterFinish.
    bool MotorRunning => compressorOn && !poweredDown && !hushed && (!zeroReached || finished);

    /// <summary>A energia do parque caiu: motor, luzes e todos os sons do painel param e ficam parados.</summary>
    public void PowerDown()
    {
        poweredDown = true;
        SetLamps(false);
        if (repairAudio != null) repairAudio.Silence();
        // Sem energia o boneco para: a animacao (idle) congela na pose em que estava.
        var head = ResolveHead();
        var anim = head != null ? head.GetComponentInParent<Animator>() : null;
        if (anim != null) anim.speed = 0f;
    }
    float MotorSpeed01 => finished ? finishedSpeed01 : headAngle / TotalAngle;

    /// <summary>Pistao, manometro e vapor seguem a respiracao do compressor e aceleram com o angulo.</summary>
    void AnimateMachine()
    {
        bool running = MotorRunning && repairAudio != null;
        float env = running ? repairAudio.BreathEnvelope : 0f;
        float speed = MotorSpeed01;
        if (pistonRod != null)
            pistonRod.localPosition = pistonRest + new Vector3(0f, pistonStroke * env, 0f);
        if (gaugeNeedle != null)
        {
            float pressure = running ? Mathf.Lerp(0.35f, 0.85f, speed) + 0.1f * env : 0f;
            float tremble = running ? (Mathf.PerlinNoise(Time.time * 30f, 3.7f) - 0.5f) * 2f * Mathf.Lerp(2f, 14f, speed) : 0f;
            gaugeNeedle.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(gaugeRange.x, gaugeRange.y, pressure) + tremble);
        }
        if (steamJets != null)
            foreach (var ps in steamJets)
            {
                if (ps == null) continue;
                var em = ps.emission;
                em.rateOverTime = steamMaxRate * env * Mathf.Lerp(0.5f, 1.4f, speed);
                if (running && !ps.isPlaying) ps.Play();
                else if (!running && ps.isPlaying) ps.Stop();
            }
    }

    // Com um vazamento aberto a manivela trava e a unica saida e a fita: ela pisca ate o jogador pega-la.
    // Sem isso o painel parecia travado (o vazamento so mostra um jato de gas fino).
    bool tapePulsing;
    void PulseTape()
    {
        if (tape == null) return;
        bool want = activeLock >= 0 && drag != Drag.Tape && tapeApply == null && hovered != tape;
        if (want)
        {
            tapePulsing = true;
            tape.SetHighlight(Mathf.Sin(Time.time * 7f) > 0f, hoverColor);
        }
        else if (tapePulsing)
        {
            tapePulsing = false;
            if (hovered != tape) tape.SetHighlight(false, hoverColor);
        }
    }

    void PulseSocket()
    {
        if (socketMarker == null || socketMarker.Length == 0) return;
        bool show = drag == Drag.Hose;
        var c = Color.Lerp(new Color(0.2f, 0.7f, 0.2f), new Color(0.6f, 1f, 0.5f), 0.5f + 0.5f * Mathf.Sin(Time.time * 8f));
        ZatanRepairPart.Tint(socketMarker, show, c);
    }

    protected override void Tick(Camera viewCamera)
    {
        TickInput(viewCamera);
        UpdateHints();
    }

    /// <summary>
    /// O proximo passo: a peca que o jogador deve usar agora. A fita fica de fora (ela ja pisca forte no vazamento),
    /// e a estopa e a chave so contam enquanto ainda falta limpar ou ligar.
    /// </summary>
    bool IsNextStep(ZatanRepairPart p)
    {
        if (drag != Drag.None || zeroReached || !CanUse(p)) return false;
        switch (p.kind)
        {
            case ZatanRepairPart.Kind.Rag: return !(DialClean && GearClean);
            case ZatanRepairPart.Kind.Switch: return !compressorOn;
            case ZatanRepairPart.Kind.Crank: return activeLock < 0;
            case ZatanRepairPart.Kind.Tape: return false;
        }
        return true;
    }

    void UpdateHints()
    {
        float level = MinigameHint.Level;
        foreach (var p in parts)
            if (p != hovered && p != tape) p.SetHint(IsNextStep(p) ? level : 0f, hoverColor);
    }

    void ClearHints()
    {
        foreach (var p in parts) if (p != hovered && p != tape) p.SetHint(0f, hoverColor);
    }

    void TickInput(Camera viewCamera)
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        Vector2 mp = mouse.position.ReadValue();
        Ray ray = viewCamera.ScreenPointToRay(mp);
        bool down = mouse.leftButton.wasPressedThisFrame;
        bool held = mouse.leftButton.isPressed;

        if (drag != Drag.None)
        {
            switch (drag)
            {
                case Drag.Cover: SetHover(cover); UpdateCover(ray, held); break;
                case Drag.Rag: SetHover(rag); UpdateRag(ray, held); break;
                case Drag.Hose: SetHover(hose); UpdateHose(ray, held); break;
                case Drag.CrankCarry: SetHover(crank); UpdateCrankCarry(ray, held); break;
                case Drag.CrankTurn: SetHover(crank); UpdateCrankTurn(viewCamera, mp, held); break;
                case Drag.Tape: SetHover(tape); UpdateTape(ray, held); break;
            }
            return;
        }

        var hit = Pick(ray, out Vector3 hitPoint);
        var usable = hit != null && CanUse(hit) ? hit : null;
        SetHover(usable);
        if (down && usable != null) BeginDrag(viewCamera, usable, ray, mp, hitPoint);
    }

    protected override void OnExitRequested()
    {
        SetHover(null);
        ClearHints();
        // Solta o que estiver na mao: o resto do progresso fica como esta.
        switch (drag)
        {
            case Drag.Cover: ReleaseCover(instant: true); break;
            case Drag.Rag: ReleaseRag(instant: true); break;
            case Drag.Hose: ReleaseHose(instant: true); break;
            case Drag.CrankCarry: ReleaseCrank(instant: true); break;
            case Drag.CrankTurn: EndCrankTurn(); break;
            case Drag.Tape: ReleaseTape(instant: true); break;
        }
        FinishTapeNow();
    }

    ZatanRepairPart Pick(Ray ray, out Vector3 point)
    {
        var hits = Physics.RaycastAll(ray, 5f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits)
        {
            var p = h.collider.GetComponent<ZatanRepairPart>();
            if (p != null && p.transform.IsChildOf(transform)) { point = h.point; return p; }
        }
        point = default;
        return null;
    }

    void SetHover(ZatanRepairPart p)
    {
        if (hovered == p) return;
        if (hovered != null) hovered.SetHighlight(false, hoverColor);
        hovered = p;
        if (hovered != null) hovered.SetHighlight(true, hoverColor);
    }

    /// <param name="hit">O ponto da peça que o jogador clicou: ele fica embaixo do cursor durante o arrasto.</param>
    void BeginDrag(Camera cam, ZatanRepairPart part, Ray ray, Vector2 mp, Vector3 hit)
    {
        switch (part.kind)
        {
            case ZatanRepairPart.Kind.Cover:
                StopGlide(ref coverGlide);
                drag = Drag.Cover;
                dragStart = transform.InverseTransformPoint(hit);   // puxa no plano do ponto clicado: a tampa anda junto, 1:1
                break;

            case ZatanRepairPart.Kind.Rag:
                StopGlide(ref ragGlide);
                drag = Drag.Rag;
                scrubLevel = 0f;
                GrabOffset(rag.transform, hit);
                break;

            case ZatanRepairPart.Kind.Tape:
                StopGlide(ref tapeGlide);
                drag = Drag.Tape;
                scrubLevel = 0f;
                GrabOffset(tape.transform, hit);
                break;

            case ZatanRepairPart.Kind.Hose:
                StopGlide(ref hoseGlide);
                drag = Drag.Hose;
                GrabOffset(hose.transform, hit);
                break;

            case ZatanRepairPart.Kind.Switch:
                ToggleSwitch();
                break;

            case ZatanRepairPart.Kind.Crank:
                StopGlide(ref crankGlide);
                if (crankOnAxle)
                {
                    drag = Drag.CrankTurn;
                    effortLevel = 0f;
                    if (!MouseAngle(cam, mp, axleSlot.position, out prevMouseAngle)) prevMouseAngle = 0f;
                }
                else
                {
                    drag = Drag.CrankCarry;
                    GrabOffset(crank.transform, hit);
                }
                break;
        }
    }

    // =================================================================
    // Passo 1: abrir o painel
    // =================================================================

    void UpdateCover(Ray ray, bool held)
    {
        if (!coverOff) PullCover(ray); else FollowMouse(cover.transform, ray, CoverLiftZ);
        if (!held) ReleaseCover(instant: false);
    }

    /// <summary>A tampa acompanha o mouse 1:1 desde o clique; depois de <see cref="coverOpenDistance"/> ela solta com um clique.</summary>
    void PullCover(Ray ray)
    {
        if (!LocalPoint(ray, dragStart.z, out var p)) return;
        Vector3 delta = p - dragStart;
        delta.z = 0f;
        cover.transform.localPosition = coverAnchor.localPosition + delta;
        if (delta.magnitude < coverOpenDistance) return;
        coverOff = true;
        GrabOffset(cover.transform, transform.TransformPoint(p));   // p: o ponto clicado, que andou junto com a tampa
        if (repairAudio != null) repairAudio.Click();
    }

    void ReleaseCover(bool instant)
    {
        drag = Drag.None;
        float time = instant ? 0f : 0.15f;
        if (!coverOff)   // soltou antes de vencer a resistencia: volta para o lugar
        {
            Glide(ref coverGlide, cover.transform, coverAnchor.localPosition, coverAnchor.localRotation, time, null);
            return;
        }
        cover.GetComponent<Collider>().enabled = false;   // a tampa fica de lado: nao ha passo para fecha-la
        Glide(ref coverGlide, cover.transform, coverRest.localPosition, coverRest.localRotation, time, null);
    }

    // =================================================================
    // Passo 2: limpar com a estopa
    // =================================================================

    void UpdateRag(Ray ray, bool held)
    {
        scrubLevel = 0f;
        if (LocalPoint(ray, RagZ - grabOffset.z, out var p))
        {
            Vector3 want = p + grabOffset;
            want.z = RagZ;
            want.x = Mathf.Clamp(want.x, -0.6f, 0.6f);
            want.y = Mathf.Clamp(want.y, -0.4f, 0.4f);
            Vector3 prev = rag.transform.localPosition;
            Vector3 next = Vector3.Lerp(prev, want, 1f - Mathf.Exp(-30f * Time.deltaTime));
            rag.transform.localPosition = next;
            Vector3 d = next - prev;
            d.z = 0f;
            ScrubAt(next, d.magnitude);
        }
        if (!held) ReleaseRag(instant: false);
    }

    /// <summary>A estopa percorreu dist sobre a posicao pos (local do painel) e limpa o piche. A fita nao esfrega: ver ApplyTape.</summary>
    void ScrubAt(Vector3 pos, float dist)
    {
        foreach (var area in areas)
        {
            if (area.Seal) continue;
            if (!area.Active || area.IsClean || !area.Contains(pos, RagRadius)) continue;
            scrubLevel = Mathf.Clamp01(dist / Mathf.Max(Time.deltaTime, 0.0001f) / 0.5f);
            if (area.Scrub(dist)) OnAreaCleaned(area);
            return;
        }
    }

    void OnAreaCleaned(ZatanScrubArea area)
    {
        if (repairAudio != null) repairAudio.Click();
        if (activeLock >= 0 && locks[activeLock].joint == area)
        {
            locks[activeLock].done = true;
            if (locks[activeLock].gas != null) locks[activeLock].gas.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            activeLock = -1;
        }
    }

    void ReleaseRag(bool instant)
    {
        drag = Drag.None;
        scrubLevel = 0f;
        Glide(ref ragGlide, rag.transform, ragHome.localPosition, ragHome.localRotation, instant ? 0f : 0.2f, null);
    }

    // =================================================================
    // Passo 6: vedar o vazamento de gas com a fita
    // =================================================================

    void UpdateTape(Ray ray, bool held)
    {
        scrubLevel = 0f;
        if (LocalPoint(ray, TapeZ - grabOffset.z, out var p))
        {
            Vector3 want = p + grabOffset;
            want.z = TapeZ;
            want.x = Mathf.Clamp(want.x, -0.6f, 0.6f);
            want.y = Mathf.Clamp(want.y, -0.4f, 0.4f);
            Vector3 next = Vector3.Lerp(tape.transform.localPosition, want, 1f - Mathf.Exp(-30f * Time.deltaTime));
            tape.transform.localPosition = next;
            // Basta encostar o rolo no vazamento: a fita se aplica sozinha.
            var joint = activeLock >= 0 ? locks[activeLock].joint : null;
            if (joint != null && joint.Active && !joint.IsClean && joint.Contains(next, RagRadius))
            {
                drag = Drag.None;
                StopGlide(ref tapeGlide);
                tapingArea = joint;
                tapeApply = StartCoroutine(ApplyTape(joint));
                return;
            }
        }
        if (!held) ReleaseTape(instant: false);
    }

    /// <summary>
    /// O rolo vai ao topo da junta, desce por ela girando enquanto a fita aparece, e volta sozinho para o lugar.
    /// </summary>
    IEnumerator ApplyTape(ZatanScrubArea joint)
    {
        Transform patch = joint.Decal;
        Vector3 center = transform.InverseTransformPoint(joint.DecalCenter);
        Vector3 along = transform.InverseTransformDirection(patch.up);
        along.z = 0f;
        along = along.sqrMagnitude > 0.0001f ? along.normalized : Vector3.up;
        float half = 0.5f * joint.DecalLength;
        Vector3 start = center + along * half, end = center - along * half;
        start.z = end.z = TapeZ;
        Quaternion rot0 = tapeHome.localRotation;

        // Ao topo da junta.
        bool there = false;
        Glide(ref tapeGlide, tape.transform, start, rot0, 0.15f, () => there = true);
        while (!there) yield return null;

        // Desce desenrolando: a fita aparece na junta ao mesmo tempo.
        float required = joint.RequiredDistance;
        for (float k = 0f; k < 1f; )
        {
            float step = Time.deltaTime / tapeApplySeconds;
            k = Mathf.Min(1f, k + step);
            float s = Mathf.SmoothStep(0f, 1f, k);
            tape.transform.SetLocalPositionAndRotation(Vector3.Lerp(start, end, s), rot0 * Quaternion.Euler(0f, 0f, -540f * s));
            if (joint.Scrub(required * step * 1.001f)) OnAreaCleaned(joint);
            yield return null;
        }
        if (!joint.IsClean && joint.Scrub(required)) OnAreaCleaned(joint);

        // Volta sozinho para o lugar.
        tapeApply = null;
        tapingArea = null;
        Glide(ref tapeGlide, tape.transform, tapeHome.localPosition, tapeHome.localRotation, tapeReturnSeconds, null);
    }

    /// <summary>Saiu no meio da animacao: a fita termina de vedar na hora e o rolo volta ao lugar.</summary>
    void FinishTapeNow()
    {
        if (tapeApply == null) return;
        StopCoroutine(tapeApply);
        tapeApply = null;
        if (tapingArea != null && !tapingArea.IsClean && tapingArea.Scrub(tapingArea.RequiredDistance + 1f)) OnAreaCleaned(tapingArea);
        tapingArea = null;
        Glide(ref tapeGlide, tape.transform, tapeHome.localPosition, tapeHome.localRotation, 0f, null);
    }

    void ReleaseTape(bool instant)
    {
        drag = Drag.None;
        scrubLevel = 0f;
        Glide(ref tapeGlide, tape.transform, tapeHome.localPosition, tapeHome.localRotation, instant ? 0f : 0.2f, null);
    }

    // =================================================================
    // Passo 3: reconectar o ar
    // =================================================================

    void UpdateHose(Ray ray, bool held)
    {
        FollowMouse(hose.transform, ray, HoseZ);
        if (!held) ReleaseHose(instant: false);
    }

    void ReleaseHose(bool instant)
    {
        drag = Drag.None;
        float time = instant ? 0f : 0.15f;
        Vector3 d = hose.transform.localPosition - valveSocket.localPosition;
        d.z = 0f;
        if (d.magnitude <= hoseSnapDistance)
        {
            hoseConnected = true;
            hose.GetComponent<Collider>().enabled = false;
            Glide(ref hoseGlide, hose.transform, valveSocket.localPosition, valveSocket.localRotation, time, () =>
            {
                if (repairAudio != null) repairAudio.Click();
            });
        }
        else Glide(ref hoseGlide, hose.transform, hoseRest.localPosition, hoseRest.localRotation, time, null);
    }

    /// <summary>Mangueira como uma curva que cai entre a ponta fixa e a ponta solta.</summary>
    void DrawHose()
    {
        if (hoseLine == null || hoseAnchor == null || hose == null) return;
        int n = hoseLine.positionCount;
        Vector3 a = hoseAnchor.localPosition, b = hose.transform.localPosition;
        float slack = hoseConnected ? 0.5f : 1f;
        Vector3 c = (a + b) * 0.5f + new Vector3(0f, -hoseSag * slack - Vector3.Distance(a, b) * 0.15f, -0.015f);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)(n - 1);
            hoseLine.SetPosition(i, (1f - t) * (1f - t) * a + 2f * (1f - t) * t * c + t * t * b);
        }
    }

    // =================================================================
    // Passo 4: chave geral
    // =================================================================

    float SwitchTarget => switchVisualOn ? 1f : 0f;

    void ToggleSwitch()
    {
        switchVisualOn = !switchVisualOn;
        if (!compressorOn)
        {
            // Primeira vez: liga de verdade. Depois disso a chave e so visual.
            compressorOn = true;
            if (repairAudio != null) repairAudio.Clunk();
            NoiseSystem.Emit(transform.position, clunkNoiseRadius, NoiseSource.Machine);
            StartCoroutine(FlickerLamps());
        }
        else if (repairAudio != null) repairAudio.Clunk(0.8f);
    }

    void ApplySwitch(bool instant)
    {
        if (switchLever == null) return;
        if (instant) switchT = SwitchTarget;
        // De -180 (para baixo) a 0 (para cima) em torno do X local: a ponta passa por -Z, a frente do painel.
        float angle = Mathf.Lerp(-180f, 0f, Mathf.SmoothStep(0f, 1f, switchT));
        switchLever.localRotation = Quaternion.Euler(angle, 0f, 0f);
    }

    IEnumerator FlickerLamps()
    {
        for (int i = 0; i < 9; i++)
        {
            SetLamps(i % 2 == 0, Random.value);
            yield return new WaitForSeconds(Random.Range(0.04f, 0.14f));
        }
        if (!zeroReached) SetLamps(true);
    }

    /// <summary>Acende ou apaga as luzes. chance &lt; 1 acende so algumas (para piscar).</summary>
    void SetLamps(bool on, float chance = 1f)
    {
        if (lamps == null) return;
        if (poweredDown) on = false;   // sem energia nada acende
        for (int i = 0; i < lamps.Length; i++)
        {
            if (lamps[i] == null) continue;
            bool lit = on && (chance >= 1f || Random.value < chance);
            Material m = lit && lampOnMaterials != null && lampOnMaterials.Length > 0
                ? lampOnMaterials[i % lampOnMaterials.Length] : lampOffMaterial;
            if (m != null) lamps[i].sharedMaterial = m;
        }
    }

    // =================================================================
    // Passos 5 e 6: manivela
    // =================================================================

    void UpdateCrankCarry(Ray ray, bool held)
    {
        FollowMouse(crank.transform, ray, CrankZ);
        if (!held) ReleaseCrank(instant: false);
    }

    void ReleaseCrank(bool instant)
    {
        drag = Drag.None;
        float time = instant ? 0f : 0.15f;
        Vector3 d = crank.transform.localPosition - axleSlot.localPosition;
        d.z = 0f;
        if (d.magnitude <= crankSnapDistance)
        {
            crankOnAxle = true;
            Glide(ref crankGlide, crank.transform, axleSlot.localPosition, Quaternion.Euler(0f, 0f, -crankVisual), time, () =>
            {
                if (repairAudio != null) repairAudio.Click();
            });
        }
        else Glide(ref crankGlide, crank.transform, crankHome.localPosition, crankHome.localRotation, time, null);
    }

    void UpdateCrankTurn(Camera cam, Vector2 mp, bool held)
    {
        if (!held) { EndCrankTurn(); return; }
        if (!MouseAngle(cam, mp, axleSlot.position, out float a)) return;
        float delta = Mathf.DeltaAngle(prevMouseAngle, a);
        prevMouseAngle = a;
        if (Mathf.Abs(delta) > 60f) return;   // pulo do mouse, nao um giro

        // Soh o sentido horario avanca. Girar ao contrario nao faz nada.
        float forward = Mathf.Max(0f, delta);
        float speed = forward / Mathf.Max(Time.deltaTime, 0.0001f);
        effortLevel = Mathf.Lerp(effortLevel, Mathf.Clamp01(speed / 240f), 1f - Mathf.Exp(-12f * Time.deltaTime));
        if (forward <= 0f) return;

        if (activeLock >= 0)   // travada: o motor forca e nada se move
        {
            effortLevel = Mathf.Max(effortLevel, 0.6f);
            return;
        }

        float p01 = headAngle / TotalAngle;
        float weight = Mathf.Max(minWeight, weightCurve.Evaluate(p01));
        float next = headAngle + forward / 360f * degreesPerTurn * weight;
        crankVisual += forward;
        crank.transform.localRotation = Quaternion.Euler(0f, 0f, -crankVisual);

        for (int i = 0; i < locks.Length; i++)
        {
            if (locks[i].done || locks[i].angle <= headAngle || next < locks[i].angle) continue;
            next = locks[i].angle;
            headAngle = next;
            ApplyAngle();
            StartLock(i);
            return;
        }

        headAngle = Mathf.Min(next, TotalAngle);
        ApplyAngle();
        if (headAngle >= TotalAngle) Zero();
    }

    void EndCrankTurn()
    {
        drag = Drag.None;
        effortLevel = 0f;
    }

    void StartLock(int i)
    {
        activeLock = i;
        var l = locks[i];
        if (l.joint != null) l.joint.Activate(animate: true);
        if (l.gas != null) l.gas.Play();
        if (repairAudio != null) repairAudio.Click();
        // O cano estoura: o vapor sai de uma vez, no ponto que vaza.
        if (steamBurstClip != null)
        {
            Vector3 at = l.gas != null ? l.gas.transform.position : transform.position;
            AudioSource.PlayClipAtPoint(steamBurstClip, at, steamBurstVolume);
        }
    }

    void ApplyAngle()
    {
        if (pointer != null) pointer.localRotation = Quaternion.Euler(0f, 0f, TotalAngle - headAngle);
        if (gearVisual != null) gearVisual.localRotation = Quaternion.Euler(0f, 0f, -headAngle * GearRatio);
    }

    /// <summary>Gira a cabeca em torno da vertical do mundo. Roda no LateUpdate, depois do Animator do rig.</summary>
    void ApplyHead()
    {
        var head = ResolveHead();
        if (head == null) return;
        head.localRotation = headRestLocal;
        if (headYaw != 0f) head.rotation = Quaternion.AngleAxis(headYaw, Vector3.up) * head.rotation;
    }

    // =================================================================
    // Passo 7: zero
    // =================================================================

    void Zero()
    {
        zeroReached = true;
        EndCrankTurn();
        SetHover(null);
        Debug.Log("[ZatanRepair] zero alcancado", this);
        onZeroReached?.Invoke();

        // A engrenagem trava com um clique e o motor segue no ritmo de funcionamento. O jogador sai logo depois.
        if (repairAudio != null)
        {
            repairAudio.Click();
            repairAudio.Clunk(0.6f);
        }
        if (machineRunsAfterFinish && !poweredDown) finished = true;
        else
        {
            compressorOn = false;
            SetLamps(false);
            if (repairAudio != null) repairAudio.StopAll();
        }
        if (headScare && ResolveHead() != null && ViewCamera != null) StartCoroutine(HeadScare());
        else Complete(finishDelay);
    }

    public override void ForceComplete()
    {
        base.ForceComplete();
        // Pulo de etapa: a cabeca fica como depois do susto, encarando a traseira da cabine.
        if (headScare && ResolveHead() != null) headYaw = ScareYaw(StandPoint());
    }

    // =================================================================
    // Susto da cabeca
    // =================================================================

    /// <summary>Para onde o rosto do Zatan olha em repouso: para a frente da cabine, longe do painel (no plano).</summary>
    Vector3 FaceForward()
    {
        Vector3 f = headPivot.position - EntryViewPoint.position;
        f.y = 0f;
        return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
    }

    Vector3 FacePoint => headPivot.position + Vector3.up * 0.05f;

    /// <summary>Onde o jogador fica em pe: atras da cabine, sem entrar na parede que estiver la.</summary>
    Vector3 StandPoint()
    {
        Vector3 back = -FaceForward();
        float dist = scareStandBack;
        Vector3 from = EntryViewPoint.position;   // atras da cabine, fora dela
        from.y = headPivot.position.y - 0.9f;
        float fromDist = Vector3.Dot(from - headPivot.position, back);
        foreach (var hit in Physics.RaycastAll(from, back, Mathf.Max(0.1f, dist - fromDist + 0.45f), ~0, QueryTriggerInteraction.Ignore))
        {
            if (PlayerRoot != null && hit.collider.transform.IsChildOf(PlayerRoot)) continue;   // o proprio jogador nao conta
            dist = Mathf.Min(dist, fromDist + hit.distance - 0.45f);
        }
        Vector3 p = headPivot.position + back * Mathf.Max(fromDist, dist);
        p.y = 0f;
        return p;
    }

    /// <summary>Giro (graus, na vertical) para o rosto apontar para um ponto.</summary>
    float ScareYaw(Vector3 point)
    {
        Vector3 to = point - headPivot.position;
        to.y = 0f;
        return Vector3.SignedAngle(FaceForward(), to, Vector3.up);
    }

    void PlayJumpscare()
    {
        if (scareJumpscareClip == null) return;
        var go = new GameObject("Susto_Jumpscare");
        var s = go.AddComponent<AudioSource>();
        s.spatialBlend = 0f;
        s.priority = 16;
        s.clip = scareJumpscareClip;
        s.volume = scareJumpscareVolume;
        s.time = Mathf.Min(scareJumpscareStartTime, Mathf.Max(0f, scareJumpscareClip.length - 0.05f));
        s.Play();
        Destroy(go, scareJumpscareClip.length + 0.2f);
    }

    void PlaySting()
    {
        if (scareStingClip == null) return;
        var go = new GameObject("Susto_Golpe");
        var s = go.AddComponent<AudioSource>();
        s.spatialBlend = 0f;
        s.priority = 32;
        s.PlayOneShot(scareStingClip, scareStingVolume);
        Destroy(go, scareStingClip.length + 0.2f);
        Debug.Log("[ZatanRepair] golpe do giro da cabeca", this);
    }

    /// <summary>O tique-taque do susto, em loop, na cabeca do Zatan (3D). Null sem clip.</summary>
    AudioSource StartTick()
    {
        if (scareTickLoop == null) return null;
        var go = new GameObject("Susto_TiqueTaque");
        go.transform.position = headPivot.position;
        var s = go.AddComponent<AudioSource>();
        s.clip = scareTickLoop;
        s.loop = true;
        s.volume = scareTickVolume;
        s.spatialBlend = 1f;
        s.minDistance = 1.5f;
        s.maxDistance = 15f;
        s.Play();
        return s;
    }

    /// <summary>
    /// O fade do tique-taque roda no proprio objeto do som: a cabine (e este minigame) e trocada pela amassada logo depois,
    /// e uma corrotina aqui pararia no meio, deixando o loop tocando para sempre.
    /// </summary>
    static IEnumerator FadeOutAndDestroy(AudioSource s, float seconds)
    {
        s.gameObject.AddComponent<SoundFader>().Begin(seconds);
        yield break;
    }

    sealed class SoundFader : MonoBehaviour
    {
        AudioSource source;
        float v0, duration, t;

        public void Begin(float seconds)
        {
            source = GetComponent<AudioSource>();
            v0 = source.volume;
            duration = Mathf.Max(0.05f, seconds);
        }

        void Update()
        {
            t += Time.deltaTime / duration;
            source.volume = v0 * Mathf.Clamp01(1f - t);
            if (t >= 1f) Destroy(gameObject);
        }
    }

    IEnumerator HeadScare()
    {
        var cam = ViewCamera;
        var lens = cam.GetComponent<Camera>();
        float fov0 = lens != null ? lens.fieldOfView : 60f;
        bool zoom = lens != null && scareFov > 0f;
        yield return new WaitForSeconds(scareStartDelay);   // o clique do zero assenta

        // O jogador ja fica em pe, um pouco atras da cabine, olhando para o rosto do Zatan. A camera sobe do painel
        // ate a vista dele: quando o susto acaba, ele e solto ali mesmo, sem a camera voltar para lugar nenhum.
        PlacePlayer(StandPoint(), FacePoint);
        PlayerViewPose(out Vector3 endPos, out Quaternion endRot);

        // A luz de trabalho do minigame vira a lanterna de verdade enquanto o jogador se levanta: no apagao ela ja esta
        // acesa e apontada para o rosto dele, e nada troca de uma vez quando ele e solto.
        var flashlight = PlayerRoot != null ? PlayerRoot.GetComponentInChildren<Jamlloween.Flashlight.PlayerFlashlight>(true) : null;
        if (flashlight != null)
        {
            flashlight.SetOn(true);
            flashlight.SetWorkMode(false, scareCameraMove + 0.05f);
        }
        Vector3 startPos = cam.position;
        Quaternion startRot = cam.rotation;
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, scareCameraMove))
        {
            float k = Mathf.SmoothStep(0f, 1f, t);
            cam.SetPositionAndRotation(Vector3.Lerp(startPos, endPos, k), Quaternion.Slerp(startRot, endRot, k));
            if (zoom) lens.fieldOfView = Mathf.Lerp(fov0, scareFov, k);
            yield return null;
        }
        cam.SetPositionAndRotation(endPos, endRot);
        if (zoom) lens.fieldOfView = scareFov;

        yield return new WaitForSeconds(scareCalm);
        if (scareHush > 0f)
        {
            hushed = true;
            yield return new WaitForSeconds(scareHush);
        }
        hushed = true;   // a maquina para junto com o giro

        // 1. A cabeca vira "clique a clique", devagar, ate perto da metade do caminho: um dente da engrenagem por vez.
        float target = ScareYaw(endPos);
        AudioSource tick = StartTick();
        float clickStep = Mathf.Sign(target) * Mathf.Max(0.5f, scareClickDegrees);
        float halfway = target * scareClickPortion;
        while (Mathf.Abs(headYaw) < Mathf.Abs(halfway) - 0.01f)
        {
            float from0 = headYaw;
            float to = Mathf.Abs(from0 + clickStep) > Mathf.Abs(halfway) ? halfway : from0 + clickStep;
            if (repairAudio != null) repairAudio.Click();
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.05f)   // o dente pula rapido...
            {
                headYaw = Mathf.Lerp(from0, to, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            headYaw = to;
            yield return new WaitForSeconds(Random.Range(scareClickInterval.x, scareClickInterval.y));   // ...e para
        }

        // 2. De repente o resto do giro, de uma vez, com o som de jumpscare: passa um pouco do ponto e trava com um tremido.
        if (scareSnapClip != null) AudioSource.PlayClipAtPoint(scareSnapClip, headPivot.position, scareSnapVolume);
        PlayJumpscare();
        float snapFrom = headYaw;
        for (float t = 0f; t < 1f; t += Time.deltaTime / scareSnapTime)
        {
            float k = 1f - Mathf.Pow(1f - t, 3f);
            headYaw = Mathf.Lerp(snapFrom, target * 1.06f, k);   // passa 6% do alvo
            yield return null;
        }
        float[] settle = { 1.06f, 0.97f, 1.015f, 0.995f, 1f };
        foreach (float m in settle)
        {
            headYaw = target * m;
            yield return new WaitForSeconds(0.035f);
        }
        headYaw = target;
        // A cabeca terminou de girar: o golpe, baixo (opcional). Em 2D: em 3D, na cabeca, ele sumia por baixo do resto.
        PlaySting();

        // 3. O som tocou: o jogador e solto ali mesmo, ainda olhando para ele (a camera ja esta na vista dele). O zoom volta devagar.
        releasedEarly = true;
        Exit();
        if (zoom) StartCoroutine(ZoomBack(lens, fov0));

        // 4. Ele encara, com um tremor de motor; scarePowerCutDelay depois de soltar, a energia cai (a etapa conclui e apaga
        // o parque). A fala do radio vem 1 s depois disso (RadioLine.delay da etapa seguinte).
        for (float t = 0f; t < scarePowerCutDelay; t += Time.deltaTime)
        {
            headYaw = target + (Random.value - 0.5f) * 0.6f;
            yield return null;
        }
        headYaw = target;
        Complete(0f);
        if (tick != null) StartCoroutine(FadeOutAndDestroy(tick, scareTickFade));
    }

    IEnumerator ZoomBack(Camera lens, float fov0)
    {
        float from = lens.fieldOfView;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.6f)
        {
            lens.fieldOfView = Mathf.Lerp(from, fov0, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        lens.fieldOfView = fov0;
    }

    /// <summary>A cabeca do Zatan: o campo headPivot ou o filho "Head" do Zatan da cena. Guarda a rotacao de repouso na primeira vez.</summary>
    Transform ResolveHead()
    {
        if (headResolved) return headPivot;
        if (headPivot == null)
        {
            if (transform.root != transform) headPivot = FindNamed(transform.root, "Head");
        }
        if (headPivot == null) return null;
        headResolved = true;
        headRestLocal = headPivot.localRotation;
        return headPivot;
    }

    Transform FindNamed(Transform root, string childName)
    {
        if (root == null) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == childName && !t.IsChildOf(transform)) return t;
        return null;
    }

    // =================================================================
    // Utilitarios
    // =================================================================

    /// <summary>Ponto do raio no plano z (local) do painel, em coordenadas locais.</summary>
    bool LocalPoint(Ray ray, float localZ, out Vector3 local)
    {
        var plane = new Plane(transform.forward, transform.TransformPoint(0f, 0f, localZ));
        if (plane.Raycast(ray, out float d)) { local = transform.InverseTransformPoint(ray.GetPoint(d)); return true; }
        local = default;
        return false;
    }

    /// <summary>Guarda onde a peça foi pega (em coordenadas do painel): esse ponto segue o cursor, sem salto.</summary>
    void GrabOffset(Transform t, Vector3 grabbed) => grabOffset = t.localPosition - transform.InverseTransformPoint(grabbed);

    /// <summary>
    /// A peça flutua com o centro no plano <paramref name="planeZ"/>; o raio do cursor corta o plano da altura do ponto
    /// pego, então ele fica embaixo do cursor. A peça sai do painel até essa altura aos poucos, pela suavização.
    /// </summary>
    void FollowMouse(Transform t, Ray ray, float planeZ)
    {
        if (!LocalPoint(ray, planeZ - grabOffset.z, out var p)) return;
        Vector3 target = p + grabOffset;
        target.z = planeZ;
        target.x = Mathf.Clamp(target.x, -0.6f, 0.6f);
        target.y = Mathf.Clamp(target.y, -0.5f, 0.4f);
        t.localPosition = Vector3.Lerp(t.localPosition, target, 1f - Mathf.Exp(-30f * Time.deltaTime));
    }

    /// <summary>Angulo do mouse em volta de um ponto 3D na tela, em graus, no sentido horario a partir de cima.</summary>
    static bool MouseAngle(Camera cam, Vector2 mp, Vector3 worldCenter, out float angle)
    {
        Vector2 center = cam.WorldToScreenPoint(worldCenter);
        Vector2 v = mp - center;
        angle = Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg;
        return v.sqrMagnitude > 100f;   // perto demais do centro o angulo fica instavel
    }

    void StopGlide(ref Coroutine c)
    {
        if (c != null) StopCoroutine(c);
        c = null;
    }

    void Glide(ref Coroutine slot, Transform t, Vector3 localPos, Quaternion localRot, float duration, System.Action done)
    {
        StopGlide(ref slot);
        if (duration <= 0f)
        {
            t.SetLocalPositionAndRotation(localPos, localRot);
            done?.Invoke();
            return;
        }
        slot = StartCoroutine(GlideRoutine(t, localPos, localRot, duration, done));
    }

    IEnumerator GlideRoutine(Transform t, Vector3 localPos, Quaternion localRot, float duration, System.Action done)
    {
        Vector3 p0 = t.localPosition;
        Quaternion r0 = t.localRotation;
        for (float k = 0f; k < 1f; k += Time.deltaTime / duration)
        {
            float s = Mathf.SmoothStep(0f, 1f, k);
            t.SetLocalPositionAndRotation(Vector3.Lerp(p0, localPos, s), Quaternion.Slerp(r0, localRot, s));
            yield return null;
        }
        t.SetLocalPositionAndRotation(localPos, localRot);
        done?.Invoke();
    }
}
