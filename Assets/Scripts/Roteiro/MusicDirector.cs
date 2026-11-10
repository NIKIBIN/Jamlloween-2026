using System;
using Jamlloween.Progression;
using UnityEngine;

namespace Jamlloween.Roteiro
{
    /// <summary>
    /// The background score, two looping 2D tracks:
    /// - Ambient (Misfortune): in the main menu once the options are up (MenuShown/MenuClosed, from MainMenu), then in the
    ///   game only while the player is outside the trailer, quiet, under the ambience sounds.
    /// - Dark (Isn't Your Lucky Day): from the moment the player looks at Zatan's wrecked booth (after the named event
    ///   <see cref="darkAfterEvent"/>) to the end of the game, everywhere. It starts loud for the tension and sinks slowly
    ///   to a low bed over <see cref="darkSettleSeconds"/>. It takes the ambient track's place.
    /// Both fade out while any of <see cref="duckFor"/> plays (the chase music, the carousel, the credits).
    /// </summary>
    public sealed class MusicDirector : MonoBehaviour
    {
        [SerializeField] ProgressionDirector director;
        [SerializeField] AmbienceZones zones;
        [SerializeField] AudioSource ambientSource;
        [SerializeField] AudioSource darkSource;

        [Header("Ambiente (Misfortune)")]
        [SerializeField, Range(0f, 1f)] float menuVolume = 0.5f;
        [Tooltip("Do lado de fora do trailer, no jogo: baixo, por baixo dos sons de ambientação.")]
        [SerializeField, Range(0f, 1f)] float outsideVolume = 0.14f;

        [Header("Tema sombrio (Isn't Your Lucky Day)")]
        [Tooltip("Evento nomeado depois do qual olhar a cabine destruída começa o tema.")]
        [SerializeField] string darkAfterEvent = ProgressionDirector.ZatanReleasedEvent;
        [Tooltip("A cabine destruída: o tema começa quando a câmera do jogador olha para ela.")]
        [SerializeField] Transform wreckedBooth;
        [SerializeField] Camera playerCamera;
        [Tooltip("Quão de frente a câmera precisa estar (graus a partir do centro da tela).")]
        [SerializeField, Range(5f, 60f)] float lookAngle = 22f;
        [SerializeField, Min(1f)] float lookDistance = 30f;
        [SerializeField, Range(0f, 1f)] float darkStartVolume = 0.7f;
        [SerializeField, Range(0f, 1f)] float darkEndVolume = 0.2f;
        [Tooltip("Quanto fica alto antes de começar a baixar (s).")]
        [SerializeField, Min(0f)] float darkHoldSeconds = 25f;
        [Tooltip("Quanto leva para baixar do volume inicial ao final (s).")]
        [SerializeField, Min(1f)] float darkSettleSeconds = 90f;

        [Header("Geral")]
        [Tooltip("Músicas que, tocando, fazem esta trilha sumir (perseguição, carrossel, créditos).")]
        [SerializeField] AudioSource[] duckFor = new AudioSource[0];
        [Tooltip("Velocidade das transições de volume (volume por segundo).")]
        [SerializeField, Min(0.01f)] float fadePerSecond = 0.35f;

        bool menu, waitingForLook, darkOn;
        float darkSince;

        void Awake()
        {
            if (director == null) throw new MissingReferenceException(nameof(director));
            if (zones == null) throw new MissingReferenceException(nameof(zones));
            if (ambientSource == null) throw new MissingReferenceException(nameof(ambientSource));
            if (darkSource == null) throw new MissingReferenceException(nameof(darkSource));
            if (wreckedBooth == null) throw new MissingReferenceException(nameof(wreckedBooth));
            if (playerCamera == null) throw new MissingReferenceException(nameof(playerCamera));
            if (string.IsNullOrEmpty(darkAfterEvent)) throw new InvalidOperationException($"[{name}] MusicDirector sem 'darkAfterEvent'.");
            for (int i = 0; i < duckFor.Length; i++)
                if (duckFor[i] == null) throw new MissingReferenceException($"{nameof(duckFor)}[{i}]");
            foreach (AudioSource s in new[] { ambientSource, darkSource })
            {
                s.loop = true;
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.volume = 0f;
            }
        }

        void OnEnable() => director.OnNamedEvent += OnEvent;

        void OnDisable() => director.OnNamedEvent -= OnEvent;

        void OnEvent(string id)
        {
            if (id == darkAfterEvent && !darkOn) waitingForLook = true;
        }

        /// <summary>The menu's options are on screen: the ambient theme comes up.</summary>
        public void MenuShown() => menu = true;

        /// <summary>The game starts: the ambient theme follows the player (outside the trailer only).</summary>
        public void MenuClosed() => menu = false;

        void Update()
        {
            if (waitingForLook && LookingAtBooth())
            {
                waitingForLook = false;
                darkOn = true;
                darkSince = Time.time;
                darkSource.volume = darkStartVolume;   // entra de uma vez: é o susto de ver a cabine destruída
                darkSource.Play();
            }

            bool ducked = false;
            foreach (AudioSource s in duckFor) if (Audible(s)) { ducked = true; break; }

            float ambientTarget = 0f;
            if (!darkOn && !ducked) ambientTarget = menu ? menuVolume : director.HasBegun && !zones.InTrailer ? outsideVolume : 0f;
            Fade(ambientSource, ambientTarget);

            if (darkOn)
            {
                float t = Mathf.Clamp01((Time.time - darkSince - darkHoldSeconds) / darkSettleSeconds);
                float darkTarget = ducked ? 0f : Mathf.Lerp(darkStartVolume, darkEndVolume, Mathf.SmoothStep(0f, 1f, t));
                Fade(darkSource, darkTarget);
            }
        }

        /// <summary>Tocando e ouvível: uma fonte 3D (o carrossel) só conta perto o bastante para ser ouvida.</summary>
        bool Audible(AudioSource s)
        {
            if (!s.isActiveAndEnabled || !s.isPlaying || s.volume <= 0.01f) return false;
            if (s.spatialBlend < 0.5f) return true;
            return Vector3.Distance(s.transform.position, playerCamera.transform.position) < s.maxDistance * 0.6f;
        }

        void Fade(AudioSource s, float target)
        {
            s.volume = Mathf.MoveTowards(s.volume, target, fadePerSecond * Time.deltaTime);
            if (s.volume > 0.001f && !s.isPlaying) s.Play();
            else if (s.volume <= 0.001f && target <= 0f && s.isPlaying) s.Pause();   // pausa, não para: volta de onde estava
        }

        bool LookingAtBooth()
        {
            if (!playerCamera.isActiveAndEnabled) return false;
            Vector3 eye = playerCamera.transform.position;
            Vector3 to = wreckedBooth.position + Vector3.up * 1.2f - eye;
            if (to.magnitude > lookDistance) return false;
            if (Vector3.Angle(playerCamera.transform.forward, to) > lookAngle) return false;
            // Linha de visão: nada parado entre o olho e a cabine.
            return !Physics.Raycast(eye, to.normalized, out RaycastHit hit, to.magnitude - 0.8f, ~0, QueryTriggerInteraction.Ignore)
                   || hit.collider.transform.IsChildOf(wreckedBooth.parent);
        }
    }
}
