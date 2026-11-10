using System;
using UnityEngine;

namespace Jamlloween.Roteiro
{
    /// <summary>
    /// A bola de cristal do Zatan acendendo: um brilho aditivo em volta da bola (<see cref="glowRenderer"/>, shader
    /// Jamlloween/AdditiveGlow) e uma luz pontual que ilumina tudo em volta, com sombras e sombreamento pela normal
    /// (CrystalBallLight.hlsl, somado pelos shaders da cena: quase tudo é unlit, um Light comum não aparece).
    /// Sombras em dois mapas de distâncias, feitos com raios saindo da bola:
    /// - o do cenário parado (colliders da cena), feito uma vez quando a bola acende;
    /// - o das malhas animadas (<see cref="skinnedCasters"/>: o Zatan, que não tem collider), refeito algumas vezes por
    ///   segundo com a pose do momento, para a sombra se mexer junto com ele.
    /// Acende em fade e pulsa de leve. Apagada, não soma nada nem refaz o mapa.
    /// </summary>
    public sealed class CrystalBallGlow : MonoBehaviour
    {
        [SerializeField] Renderer glowRenderer;
        [SerializeField, Min(0.05f)] float fadeSeconds = 1.6f;
        [Tooltip("Variação do brilho aceso (0 = parado).")]
        [SerializeField, Range(0f, 0.5f)] float pulse = 0.12f;
        [SerializeField, Min(0.05f)] float pulseSpeed = 1.3f;

        [Header("Luz")]
        [SerializeField] Color color = new Color(0.85f, 0.95f, 0.92f, 1f);
        [SerializeField, Min(0f)] float intensity = 2.5f;
        [Tooltip("Até onde a luz chega (m).")]
        [SerializeField, Min(0.1f)] float range = 7f;

        [Header("Sombras do cenário (feitas uma vez)")]
        [Tooltip("Largura do mapa de sombra (a altura é a metade). Mais = sombra mais nítida, mas mais raios na hora de fazer.")]
        [SerializeField, Range(64, 1024)] int shadowResolution = 512;
        [Tooltip("Folga antes de um ponto contar como na sombra (m): evita manchas na própria superfície que a luz bate.")]
        [SerializeField, Min(0f)] float shadowBias = 0.06f;
        [Tooltip("Suavidade da borda da sombra, em texels do mapa.")]
        [SerializeField, Min(0f)] float shadowBlur = 1.2f;
        [Tooltip("Camadas que fazem sombra.")]
        [SerializeField] LayerMask shadowCasters = ~0;
        [Tooltip("Os raios começam a esta distância da bola (m): a própria bola, que faz parte da malha da cabine, não faz sombra.")]
        [SerializeField, Min(0f)] float ignoreNearer = 0.14f;

        [Header("Sombras que se mexem (o Zatan)")]
        [Tooltip("Malhas animadas sem collider que fazem sombra: a pose delas é refeita no mapa enquanto a bola está acesa.")]
        [SerializeField] SkinnedMeshRenderer[] skinnedCasters = new SkinnedMeshRenderer[0];
        [Tooltip("Largura do mapa das malhas animadas (a altura é a metade). Menor = mais barato, borda mais mole.")]
        [SerializeField, Range(32, 512)] int dynamicResolution = 128;
        [Tooltip("Raios por quadro para o mapa das malhas animadas: o mapa é refeito aos poucos, em vários quadros, e só troca na tela quando fica pronto. Mais = sombra que acompanha mais rápido, mas custa mais por quadro.")]
        [SerializeField, Range(256, 16384)] int dynamicRaysPerFrame = 2048;
        [SerializeField, Min(0f)] float dynamicBlur = 1f;

        static readonly int LevelId = Shader.PropertyToID("_Level");
        static readonly int PositionId = Shader.PropertyToID("_BallLightPosition");
        static readonly int ColorId = Shader.PropertyToID("_BallLightColor");
        static readonly int ParamsId = Shader.PropertyToID("_BallShadowParams");
        static readonly int ReadyId = Shader.PropertyToID("_BallShadowReady");
        static readonly int MapId = Shader.PropertyToID("_BallShadowMap");
        static readonly int DynParamsId = Shader.PropertyToID("_BallShadowDynParams");
        static readonly int DynReadyId = Shader.PropertyToID("_BallShadowDynReady");
        static readonly int DynMapId = Shader.PropertyToID("_BallShadowDynMap");

        MaterialPropertyBlock block;
        Texture2D shadowMap, dynamicMap;
        float target, level;
        int dynamicCursor;   // o próximo texel do mapa animado a refazer; 0 = começa um mapa novo (pose nova)

        // As malhas animadas: uma pose assada por quadro num collider escondido, testado só por ele (Collider.Raycast).
        Mesh[] poses;
        MeshCollider[] poseColliders;
        Vector3[] dynamicDirs;
        float[] dynamicData;

        void Awake()
        {
            if (glowRenderer == null) throw new InvalidOperationException($"[{name}] CrystalBallGlow sem 'glowRenderer'.");
            for (int i = 0; i < skinnedCasters.Length; i++)
                if (skinnedCasters[i] == null) throw new InvalidOperationException($"[{name}] CrystalBallGlow: skinnedCasters[{i}] vazio.");
            block = new MaterialPropertyBlock();
            // Com "Enter Play Mode Options" (sem recarregar a cena) o objeto do editor segue para o Play Mode com estes
            // campos: os mapas começam de novo a cada Awake.
            shadowMap = dynamicMap = null;
            poses = null;
            poseColliders = null;
            dynamicDirs = null;
            dynamicData = null;
            dynamicCursor = 0;
            target = level = 0f;
            Shader.SetGlobalFloat(ReadyId, 0f);
            Shader.SetGlobalFloat(DynReadyId, 0f);
            Apply(0f);
        }

        void OnDestroy()
        {
            Shader.SetGlobalVector(ColorId, Vector4.zero);
            Shader.SetGlobalFloat(ReadyId, 0f);
            Shader.SetGlobalFloat(DynReadyId, 0f);
            if (shadowMap != null) Destroy(shadowMap);
            if (dynamicMap != null) Destroy(dynamicMap);
            if (poseColliders != null)
                for (int i = 0; i < poseColliders.Length; i++)
                {
                    Destroy(poses[i]);
                    Destroy(poseColliders[i].gameObject);
                }
        }

        public bool IsOn => target > 0f;

        /// <summary>Faz o mapa de sombra do cenário agora (é o passo caro): chame na carga, para a bola não travar o jogo ao acender.</summary>
        public void Prepare() => BakeShadows();

        public void TurnOn() { BakeShadows(); target = 1f; }

        public void TurnOff() => target = 0f;

        /// <summary>Aceso (ou apagado) de uma vez, sem o fade.</summary>
        public void Snap(bool on)
        {
            if (on) BakeShadows();
            target = on ? 1f : 0f;
            level = target;
            Apply(level);
        }

        void Update()
        {
            level = Mathf.MoveTowards(level, target, Time.deltaTime / fadeSeconds);
            float eased = Mathf.SmoothStep(0f, 1f, level);
            float wobble = 1f - pulse * 0.5f * (1f + Mathf.Sin(Time.time * pulseSpeed * Mathf.PI * 2f) * Mathf.Sin(Time.time * pulseSpeed * 2.3f));
            Apply(eased * wobble);

            if (level > 0f && dynamicDirs != null)
                StepDynamicShadows(dynamicRaysPerFrame);
            // Apagada: os colliders da pose saem da cena (no jogo nada esbarra neles).
            if (level <= 0f && target <= 0f && poseColliders != null && poseColliders.Length > 0 && poseColliders[0].enabled)
                foreach (MeshCollider c in poseColliders) c.enabled = false;
        }

        void Apply(float value)
        {
            glowRenderer.GetPropertyBlock(block);
            block.SetFloat(LevelId, value);
            glowRenderer.SetPropertyBlock(block);
            glowRenderer.enabled = value > 0.001f;

            bool on = value > 0.001f;
            Vector3 p = transform.position;
            Shader.SetGlobalVector(PositionId, new Vector4(p.x, p.y, p.z, range));
            Color c = color * (intensity * value);
            Shader.SetGlobalVector(ColorId, new Vector4(c.r, c.g, c.b, on ? 1f : 0f));
        }

        static Vector3 Direction(int x, int y, int w, int h)
        {
            float theta = (y + 0.5f) / h * Mathf.PI;          // 0 = para cima
            float phi = ((x + 0.5f) / w - 0.5f) * Mathf.PI * 2f;
            float sinT = Mathf.Sin(theta);
            return new Vector3(sinT * Mathf.Cos(phi), Mathf.Cos(theta), sinT * Mathf.Sin(phi));
        }

        static Texture2D NewMap(string mapName, int w, int h) => new Texture2D(w, h, TextureFormat.RFloat, false, true)
        {
            name = mapName,
            filterMode = FilterMode.Point,
            wrapModeU = TextureWrapMode.Repeat,
            wrapModeV = TextureWrapMode.Clamp,
        };

        /// <summary>
        /// O mapa do cenário: para cada direção (equirretangular, x = em volta, y = de cima para baixo), a distância da bola
        /// até o primeiro collider. Feito uma vez; as faces de trás contam (a bola fica dentro da cabine).
        /// </summary>
        void BakeShadows()
        {
            if (shadowMap != null) return;
            int w = shadowResolution, h = Mathf.Max(8, shadowResolution / 2);
            var data = new float[w * h];
            Vector3 origin = transform.position;
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            try
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        Vector3 dir = Direction(x, y, w, h);
                        data[y * w + x] = Physics.Raycast(origin + dir * ignoreNearer, dir, out RaycastHit hit, range, shadowCasters, QueryTriggerInteraction.Ignore)
                            ? hit.distance + ignoreNearer : range * 2f;
                    }
            }
            finally { Physics.queriesHitBackfaces = backfaces; }

            shadowMap = NewMap("CrystalBallShadowMap", w, h);
            shadowMap.SetPixelData(data, 0);
            shadowMap.Apply(false, true);
            Shader.SetGlobalTexture(MapId, shadowMap);
            Shader.SetGlobalVector(ParamsId, new Vector4(shadowBias, shadowBlur, 1f / w, 1f / h));
            Shader.SetGlobalFloat(ReadyId, 1f);

            if (skinnedCasters.Length > 0) PrepareDynamic();
        }

        void PrepareDynamic()
        {
            int w = dynamicResolution, h = Mathf.Max(8, dynamicResolution / 2);
            dynamicDirs = new Vector3[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) dynamicDirs[y * w + x] = Direction(x, y, w, h);
            dynamicData = new float[w * h];
            dynamicMap = NewMap("CrystalBallShadowMapAnimated", w, h);
            Shader.SetGlobalTexture(DynMapId, dynamicMap);
            Shader.SetGlobalVector(DynParamsId, new Vector4(0f, dynamicBlur, 1f / w, 1f / h));

            poses = new Mesh[skinnedCasters.Length];
            poseColliders = new MeshCollider[skinnedCasters.Length];
            for (int i = 0; i < skinnedCasters.Length; i++)
            {
                poses[i] = new Mesh { name = skinnedCasters[i].name + "_ShadowPose" };
                poses[i].MarkDynamic();
                var go = new GameObject(skinnedCasters[i].name + "_ShadowCaster") { hideFlags = HideFlags.HideAndDontSave };
                // Numa camada sem nada: o collider só responde ao Collider.Raycast daqui, nunca à física do jogo.
                go.layer = 31;
                poseColliders[i] = go.AddComponent<MeshCollider>();
            }
            dynamicCursor = 0;
            StepDynamicShadows(dynamicDirs.Length);   // o primeiro mapa inteiro de uma vez, já na hora de acender
        }

        /// <summary>
        /// Refaz o mapa das malhas animadas aos poucos: no começo de cada volta, assa a pose do momento num collider
        /// escondido; a cada quadro, mais 'rays' texels; quando a volta fecha, o mapa novo vai para a tela.
        /// </summary>
        void StepDynamicShadows(int rays)
        {
            if (dynamicCursor == 0)
            {
                for (int i = 0; i < skinnedCasters.Length; i++)
                {
                    SkinnedMeshRenderer skinned = skinnedCasters[i];
                    skinned.BakeMesh(poses[i], true);
                    poseColliders[i].transform.SetPositionAndRotation(skinned.transform.position, skinned.transform.rotation);
                    poseColliders[i].sharedMesh = null;      // força o recozimento com a pose nova
                    poseColliders[i].sharedMesh = poses[i];
                    poseColliders[i].enabled = true;
                }
                Physics.SyncTransforms();
            }

            Vector3 origin = transform.position;
            float far = range * 2f;
            int end = Mathf.Min(dynamicDirs.Length, dynamicCursor + rays);
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            try
            {
                for (int k = dynamicCursor; k < end; k++)
                {
                    var ray = new Ray(origin + dynamicDirs[k] * ignoreNearer, dynamicDirs[k]);
                    float best = far;
                    for (int i = 0; i < poseColliders.Length; i++)
                    {
                        MeshCollider c = poseColliders[i];
                        if (!c.bounds.IntersectRay(ray)) continue;
                        if (c.Raycast(ray, out RaycastHit hit, range) && hit.distance + ignoreNearer < best) best = hit.distance + ignoreNearer;
                    }
                    dynamicData[k] = best;
                }
            }
            finally
            {
                Physics.queriesHitBackfaces = backfaces;
            }

            dynamicCursor = end;
            if (dynamicCursor < dynamicDirs.Length) return;
            dynamicCursor = 0;
            dynamicMap.SetPixelData(dynamicData, 0);
            dynamicMap.Apply(false, false);
            Shader.SetGlobalFloat(DynReadyId, 1f);
        }
    }
}
