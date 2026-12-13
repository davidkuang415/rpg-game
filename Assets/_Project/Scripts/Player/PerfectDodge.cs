using System;
using UnityEngine;
using RPG.Core.Combat;
using RPG.Player.Combat;
using RPG.Vfx;

namespace RPG.Player
{
    /// <summary>
    /// The game's signature move: dash THROUGH an attack instead of away from it.
    ///
    /// A perfect dodge is an enemy hit that lands while the dash's invulnerability is up. It
    /// is rewarded with a brief slow-motion beat, an instant dash refund, and a COUNTER: the
    /// next attack within the window is a guaranteed, boosted crit that each class turns into
    /// something bigger (a wide staggering cleave for the Knight, a piercing shot for the
    /// Archer). Dashing away from danger is still safe; dashing into it is what pays.
    ///
    /// Only the first hit of each dash counts, so standing in a crowd and rolling is not a
    /// free chain of counters.
    /// </summary>
    [RequireComponent(typeof(PlayerDash))]
    [RequireComponent(typeof(Health))]
    public class PerfectDodge : MonoBehaviour
    {
        [Header("Counter")]
        [Tooltip("Seconds after a perfect dodge in which the next attack is a counter.")]
        [SerializeField, Min(0.1f)] private float counterWindowSeconds = 1.6f;

        [Tooltip("Damage multiplier on the counter, on top of the guaranteed crit.")]
        [SerializeField, Min(1f)] private float counterDamageMultiplier = 1.5f;

        [Tooltip("Refund the dash cooldown, so a second perfect dodge can be chained.")]
        [SerializeField] private bool refundDash = true;

        [Header("Slow motion")]
        [Tooltip("Time scale during the slow-motion beat. 1 = off.")]
        [SerializeField, Range(0.05f, 1f)] private float slowTimeScale = 0.3f;

        [Tooltip("Length of the slow-motion beat in real (unscaled) seconds.")]
        [SerializeField, Min(0f)] private float slowRealSeconds = 0.22f;

        [Header("Feedback")]
        [SerializeField] private CombatFeedbackChannel feedback;
        [SerializeField] private string perfectText = "PERFECT!";
        [SerializeField] private Color perfectColor = new Color(0.45f, 0.95f, 1f);
        [SerializeField] private Vector2 textOffset = new Vector2(0f, 1.1f);

        private PlayerDash _dash;
        private Health _health;
        private PlayerAttackBase[] _attacks;

        private bool _triggeredThisDash;
        private float _counterUntil;

        private bool _slowActive;
        private float _slowEndsAtRealTime;
        private float _baseFixedDeltaTime;

        /// <summary>Fired on each perfect dodge, with the dodged hit.</summary>
        public event Action<DamageInfo> Triggered;

        /// <summary>Fired when a counter attack is spent.</summary>
        public event Action CounterSpent;

        public bool CounterReady => Time.time < _counterUntil;
        public float CounterDamageMultiplier => counterDamageMultiplier;

        private void Awake()
        {
            _dash = GetComponent<PlayerDash>();
            _health = GetComponent<Health>();
            _attacks = GetComponents<PlayerAttackBase>();
            _baseFixedDeltaTime = Time.fixedDeltaTime;

            // Added at runtime when the prefab predates this component: borrow the channel the
            // player's hit feedback already uses.
            if (feedback == null)
            {
                var emitter = GetComponent<HitFeedbackEmitter>();
                if (emitter != null) feedback = emitter.Channel;
            }
        }

        private void OnEnable()
        {
            _health.DamageTaken += OnDamageTaken;
            _dash.Dashed += OnDashed;
        }

        private void OnDisable()
        {
            _health.DamageTaken -= OnDamageTaken;
            _dash.Dashed -= OnDashed;
            EndSlowMotion();
            _counterUntil = 0f;
        }

        private void Update()
        {
            if (_slowActive && Time.unscaledTime >= _slowEndsAtRealTime) EndSlowMotion();
        }

        private void OnDashed(Vector2 direction) => _triggeredThisDash = false;

        private void OnDamageTaken(DamageInfo info, DamageResult result)
        {
            if (!result.WasDodged || !_dash.IsInvulnerable || _triggeredThisDash) return;
            if (info.Source == null || info.Source == gameObject) return;

            _triggeredThisDash = true;
            _counterUntil = Time.time + counterWindowSeconds;

            if (refundDash) _dash.ResetCooldown();

            // The counter should come out the moment the roll ends, not wait on attack speed.
            for (int i = 0; i < _attacks.Length; i++)
            {
                if (_attacks[i] != null) _attacks[i].ReadyForCounter();
            }

            if (feedback != null)
            {
                feedback.SpawnText((Vector2)transform.position + textOffset, perfectText, perfectColor, 1.6f);
            }

            StartSlowMotion();
            Triggered?.Invoke(info);
        }

        /// <summary>Called by the attack as it fires. True if this attack is a counter.</summary>
        public bool TryConsumeCounter()
        {
            if (!CounterReady) return false;
            _counterUntil = 0f;
            CounterSpent?.Invoke();
            return true;
        }

        private void StartSlowMotion()
        {
            if (slowTimeScale >= 1f || slowRealSeconds <= 0f) return;
            // A paused game (time scale 0) is a menu: never wake it up.
            if (Time.timeScale <= 0f) return;

            if (!_slowActive) _baseFixedDeltaTime = Time.fixedDeltaTime;
            _slowActive = true;
            _slowEndsAtRealTime = Time.unscaledTime + slowRealSeconds;
            Time.timeScale = slowTimeScale;
            // Keep physics stepping at the same real-time rate, so movement stays smooth.
            Time.fixedDeltaTime = _baseFixedDeltaTime * slowTimeScale;
        }

        private void EndSlowMotion()
        {
            if (!_slowActive) return;
            _slowActive = false;
            Time.fixedDeltaTime = _baseFixedDeltaTime;
            // Only undo our own change: if a menu paused the game meanwhile, leave it paused.
            if (Mathf.Approximately(Time.timeScale, slowTimeScale)) Time.timeScale = 1f;
        }
    }
}
