using System;
using System.Collections;
using Jamlloween.Progression;
using UnityEngine;

namespace Jamlloween.Roteiro
{
    /// <summary>
    /// Quando a cabine do Zatan quebra (evento nomeado <see cref="eventName"/>), o jogador ouve o Zatan saindo dela:
    /// alguns passos que partem da cabine na direção do trailer e vão ficando mais baixos, até sumirem. Só o som:
    /// uma fonte 3D que anda pelo caminho, um passo por vez (variação de clip, tom e volume, nunca o mesmo clip seguido).
    /// </summary>
    public sealed class ZatanEscapeSteps : MonoBehaviour
    {
        [SerializeField] ProgressionDirector director;
        [SerializeField] string eventName = ProgressionDirector.ZatanReleasedEvent;
        [Tooltip("Fonte 3D dos passos: anda da cabine em direção ao trailer.")]
        [SerializeField] AudioSource source;
        [SerializeField] AudioClip[] steps = new AudioClip[0];
        [Tooltip("De onde os passos saem (a cabine).")]
        [SerializeField] Transform from;
        [Tooltip("Para onde eles vão (o trailer). Os passos andam só um pedaço do caminho.")]
        [SerializeField] Transform toward;

        [SerializeField, Min(0f)] float delay = 0.8f;
        [SerializeField, Range(1, 30)] int stepCount = 8;
        [Tooltip("Tempo entre um passo e o próximo (mínimo e máximo).")]
        [SerializeField] Vector2 stepInterval = new Vector2(0.5f, 0.62f);
        [Tooltip("Quanto cada passo avança no caminho (m).")]
        [SerializeField, Min(0.1f)] float stride = 1.1f;
        [Tooltip("Volume do primeiro e do último passo: no meio, vai baixando aos poucos.")]
        [SerializeField, Range(0f, 1f)] float startVolume = 0.95f;
        [SerializeField, Range(0f, 1f)] float endVolume = 0.08f;
        [SerializeField] Vector2 pitchRange = new Vector2(0.9f, 1.05f);

        bool played;
        int last = -1;

        void Awake()
        {
            if (director == null) throw new MissingReferenceException(nameof(director));
            if (source == null) throw new MissingReferenceException(nameof(source));
            if (from == null) throw new MissingReferenceException(nameof(from));
            if (toward == null) throw new MissingReferenceException(nameof(toward));
            if (steps.Length == 0) throw new InvalidOperationException($"[{name}] ZatanEscapeSteps sem 'steps'.");
            for (int i = 0; i < steps.Length; i++)
                if (steps[i] == null) throw new MissingReferenceException($"{nameof(steps)}[{i}]");
            source.playOnAwake = false;
            source.loop = false;
        }

        void OnEnable() => director.OnNamedEvent += OnEvent;

        void OnDisable() => director.OnNamedEvent -= OnEvent;

        void OnEvent(string id)
        {
            if (id != eventName || played) return;
            played = true;
            StartCoroutine(Walk());
        }

        IEnumerator Walk()
        {
            yield return new WaitForSeconds(delay);
            Vector3 start = from.position;
            Vector3 dir = toward.position - start;
            dir.y = 0f;
            dir.Normalize();
            for (int i = 0; i < stepCount; i++)
            {
                // Pés alternados: um pouco para cada lado do caminho.
                Vector3 side = Vector3.Cross(Vector3.up, dir) * (i % 2 == 0 ? 0.18f : -0.18f);
                source.transform.position = start + dir * (stride * (i + 1)) + side + Vector3.up * 0.1f;
                float t = stepCount > 1 ? i / (float)(stepCount - 1) : 1f;
                int k = UnityEngine.Random.Range(0, steps.Length);
                if (steps.Length > 1 && k == last) k = (k + 1) % steps.Length;
                last = k;
                source.pitch = UnityEngine.Random.Range(pitchRange.x, pitchRange.y);
                source.PlayOneShot(steps[k], Mathf.Lerp(startVolume, endVolume, t) * UnityEngine.Random.Range(0.85f, 1f));
                yield return new WaitForSeconds(UnityEngine.Random.Range(stepInterval.x, stepInterval.y));
            }
        }
    }
}
