using System;
using HeyHeyThere.PSXCarnivalKit;
using Jamlloween.Progression;
using UnityEngine;

namespace Jamlloween.Roteiro
{
    /// <summary>
    /// A porta do trailer nas fugas: abre sozinha quando a perseguição começa (o caminho até o abrigo fica livre)
    /// e fecha sozinha assim que o jogador entra no trailer (ligue PlayerEntered no onPlayerEntered do ZatanSafeRoom).
    /// Fechada assim, fica trancada enquanto o Zatan está lá fora: só destranca quando ele vai embora (ligue ZatanLeft
    /// no onZatanGaveUp do ZatanSafeRoom). Tentar abrir antes mostra <see cref="blockedText"/>.
    /// </summary>
    public sealed class SafeRoomDoor : MonoBehaviour
    {
        [Tooltip("A Machine da porta (PF_caravan).")]
        [SerializeField] Machine door;
        [Tooltip("Mostrado ao tentar abrir a porta com o Zatan ainda lá fora.")]
        [SerializeField, TextArea(1, 2)] string blockedText = "Ele ainda está lá fora... melhor esperar.";

        bool waitingForPlayer, zatanOutside;

        void Awake()
        {
            if (door == null) throw new InvalidOperationException($"[{name}] SafeRoomDoor sem 'door'.");
        }

        void OnEnable() => door.onRefused.AddListener(OnRefused);

        void OnDisable() => door.onRefused.RemoveListener(OnRefused);

        /// <summary>Abre a porta e a fecha quando o jogador entrar. Ligado no início das etapas de fuga.</summary>
        public void OpenForEscape()
        {
            if (!door.on) door.SetOn(true);
            waitingForPlayer = true;
        }

        /// <summary>O jogador entrou no trailer: fecha a porta e a tranca até o Zatan ir embora.</summary>
        public void PlayerEntered()
        {
            if (!waitingForPlayer) return;
            waitingForPlayer = false;
            if (door.on) door.SetOn(false);
            zatanOutside = true;
            door.locked = true;
        }

        /// <summary>O Zatan desistiu e sumiu: a porta volta a abrir.</summary>
        public void ZatanLeft()
        {
            if (!zatanOutside) return;
            zatanOutside = false;
            door.locked = false;
        }

        void OnRefused(string why)
        {
            if (zatanOutside && why == "locked") ProgressionDirector.ShowText(blockedText);
        }
    }
}
