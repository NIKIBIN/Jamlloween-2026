using System;
using System.Collections;
using UnityEngine;

namespace Jamlloween.Zatan
{
    /// <summary>
    /// Zatan's side of the Ferris wheel finale. Wired in the Inspector to the ride's events (FerrisWheelRide is in the game
    /// assembly, so the link is UnityEvents, not a reference):
    ///   onBoarded  -> BeginWatch:   he stands on the ground near the wheel and watches the player go up.
    ///   onHalfway  -> BeginClimb:   he leaves the ground; his footsteps climb the wheel, from the base to behind the car.
    ///   onStopped  -> PowerFailed:  the steps stop; after a moment his head rises slowly behind the car, beams first.
    /// The look back and the scare stay on the ride (onLookedBack -> ZatanDirector.FinalAttackFrom at the same point).
    /// </summary>
    public sealed class ZatanWheelFinale : MonoBehaviour
    {
        [SerializeField] ZatanDirector director;
        [Tooltip("On the ground near the wheel, on the NavMesh, in view of the player's car: where he watches from.")]
        [SerializeField] Transform watchPoint;
        [Tooltip("The eye point in the player's car (FerrisWheelRide.seat): the climb ends behind and below it.")]
        [SerializeField] Transform seat;
        [Tooltip("Behind the stopped car (FerrisWheelRide.attackPoint, placed when the wheel stops): he rises to it.")]
        [SerializeField] Transform attackPoint;

        [Header("Climb")]
        [Tooltip("3D source the climbing steps play from; it moves up the wheel.")]
        [SerializeField] AudioSource climbSource;
        [SerializeField] AudioClip[] climbSteps;
        [Tooltip("Seconds from the ground to just behind the car.")]
        [SerializeField, Min(0.5f)] float climbSeconds = 8f;
        [Tooltip("Seconds between steps (random in this range).")]
        [SerializeField] Vector2 stepGap = new Vector2(0.45f, 0.75f);
        [SerializeField] Vector2 stepPitch = new Vector2(0.85f, 1.05f);
        [SerializeField, Range(0f, 1f)] float stepVolume = 1f;
        [Tooltip("Where the climb ends, relative to the seat: metres behind it and below it.")]
        [SerializeField] Vector2 climbEndBehindBelow = new Vector2(2.2f, 3.5f);

        [Header("Rise")]
        [Tooltip("Seconds after the power fails before his head starts to rise.")]
        [SerializeField, Min(0f)] float riseDelay = 2.5f;
        [Tooltip("Metres below the attack point he starts from (out of sight under the car).")]
        [SerializeField, Min(0f)] float riseDepth = 3f;
        [Tooltip("Seconds the rise takes.")]
        [SerializeField, Min(0.1f)] float riseSeconds = 6f;

        Coroutine climb, rise;

        void Awake()
        {
            if (director == null) throw new InvalidOperationException($"[{name}] ZatanWheelFinale sem 'director'.");
            if (watchPoint == null) throw new InvalidOperationException($"[{name}] ZatanWheelFinale sem 'watchPoint'.");
            if (seat == null) throw new InvalidOperationException($"[{name}] ZatanWheelFinale sem 'seat'.");
            if (attackPoint == null) throw new InvalidOperationException($"[{name}] ZatanWheelFinale sem 'attackPoint'.");
            if (climbSource == null) throw new InvalidOperationException($"[{name}] ZatanWheelFinale sem 'climbSource'.");
            if (climbSteps == null || climbSteps.Length == 0) throw new InvalidOperationException($"[{name}] ZatanWheelFinale sem 'climbSteps'.");
            foreach (var c in climbSteps) if (c == null) throw new InvalidOperationException($"[{name}] 'climbSteps' tem item vazio.");
            climbSource.playOnAwake = false;
            climbSource.loop = false;
            climbSource.spatialBlend = 1f;
        }

        /// <summary>The player boarded: he watches from the ground.</summary>
        public void BeginWatch() => director.WatchFrom(watchPoint);

        /// <summary>Halfway up: he is gone from the ground and climbing the wheel toward the car.</summary>
        public void BeginClimb()
        {
            director.Sleep();
            if (climb != null) StopCoroutine(climb);
            climb = StartCoroutine(Climb(watchPoint.position));
        }

        /// <summary>The wheel stopped and the power failed: silence, then his head rises behind the car.</summary>
        public void PowerFailed()
        {
            if (climb != null) StopCoroutine(climb);
            climb = null;
            if (rise != null) StopCoroutine(rise);
            rise = StartCoroutine(RiseAfterDelay());
        }

        IEnumerator Climb(Vector3 from)
        {
            int last = -1;
            float next = 0f;
            for (float t = 0f; ; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / climbSeconds));
                climbSource.transform.position = Vector3.Lerp(from, ClimbEnd(), k);
                if (t >= next)
                {
                    int i = climbSteps.Length == 1 ? 0 : (last + UnityEngine.Random.Range(1, climbSteps.Length)) % climbSteps.Length;
                    last = i;
                    climbSource.pitch = UnityEngine.Random.Range(stepPitch.x, stepPitch.y);
                    climbSource.PlayOneShot(climbSteps[i], stepVolume);
                    next = t + UnityEngine.Random.Range(stepGap.x, stepGap.y);
                }
                yield return null;
            }
        }

        Vector3 ClimbEnd()
        {
            Vector3 forward = Vector3.ProjectOnPlane(seat.forward, Vector3.up).normalized;
            return seat.position - forward * climbEndBehindBelow.x - Vector3.up * climbEndBehindBelow.y;
        }

        IEnumerator RiseAfterDelay()
        {
            yield return new WaitForSeconds(riseDelay);
            rise = null;
            director.RiseBehind(attackPoint, riseDepth, riseSeconds);
        }
    }
}
