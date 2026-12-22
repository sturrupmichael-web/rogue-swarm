using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// The player's body: camera-relative running, jump, dash, slam, falling into cracks, HP and hits.
    /// Feet height and floor height are separate, so the player can be in the air.
    /// </summary>
    public class PlayerController : MonoBehaviour
    {
        [Header("Running")]
        public float MoveSpeed = 6f;
        public float TurnSpeed = 15f;            // how quickly the wizard turns to face where it walks
        public float BodyRadius = 0.5f;          // how close it can get to a wall

        [Header("Jump")]
        public float JumpHeight = 1.9f;          // clears a goblin (1.6 tall), not an orc (2.4)
        public float Gravity = 26f;
        public float JumpBuffer = 0.12f;         // a press this long before landing still counts
        public float CoyoteTime = 0.1f;          // so does a press this long after leaving the floor

        [Header("Dash")]
        public float DashDistance = 5f;
        public float DashSeconds = 0.18f;
        public int MaxDashCharges = 2;
        public float DashRecharge = 2.5f;        // seconds per charge, one after the other
        public bool DashCrossesCracks = false;   // off: dashing over a crack drops you in

        [Header("Slam (dash while airborne)")]
        public float SlamSpeed = 32f;
        public float SlamRadius = 3.5f;
        public float SlamKnockback = 15f;        // starting speed of the enemies; they slide about a fifth of this
        public float SlamGrace = 0.2f;           // no damage for this long after landing

        [Header("Perfect dodge")]
        public float PerfectWindow = 0.15f;      // only the first part of a dash counts
        public float PerfectSlowSeconds = 0.5f;
        public float PerfectSlowScale = 0.3f;
        public float PerfectCooldown = 3f;

        [Header("Health")]
        public float MaxHp = 50f;
        public float Hp;
        public float PickupRadius = 2.5f;
        public float HitRadius = 0.5f;
        public float InvulnAfterHit = 0.5f;
        public float FallDamage = 5f;
        public float InvulnAfterFall = 1f;

        const float FallDepth = 2.2f;            // this far down a crack you are put back
        const float LedgeHelp = 0.35f;           // less far down than this you can still step out
        const float SafeFromCrack = 1f;
        const float CorridorHeadroom = RoomBuilder.DoorHeight - 2.05f; // the player is 2 units tall

        public bool IsDashing => dashLeft > 0f;
        public bool IsSlamming { get; private set; }
        public bool IsFalling { get; private set; }
        public bool Grounded { get; private set; } = true;
        public int DashCharges { get; private set; }
        /// <summary>How full the charge being refilled is, 0 to 1.</summary>
        public float RechargeProgress => DashCharges >= MaxDashCharges ? 0f : rechargeTimer / DashRecharge;
        public int PerfectDodges { get; private set; }

        /// <summary>How high the feet are above the floor right here.</summary>
        public float FeetHeight => feet - WorldTerrain.Height(transform.position.x, transform.position.z);

        PlayerFeedback feedback;
        float feet;
        float verticalSpeed;
        float jumpAsked = 99f, sinceGrounded;
        float dashLeft, dashAge;
        Vector3 dashDir;
        float rechargeTimer;
        float perfectReady;
        float invuln;
        Vector3 lastSafe;

        void Awake()
        {
            Hp = MaxHp;
            DashCharges = MaxDashCharges;
            feedback = gameObject.AddComponent<PlayerFeedback>();
            Teleport(transform.position);
        }

        /// <summary>Puts the player down on the floor at this spot, standing still.</summary>
        public void Teleport(Vector3 p)
        {
            feet = WorldTerrain.Height(p.x, p.z);
            verticalSpeed = 0f;
            dashLeft = 0f;
            IsSlamming = IsFalling = false;
            Grounded = true;
            lastSafe = p;
            transform.position = new Vector3(p.x, feet + 1f, p.z);
            feedback.StopTrail();
        }

        /// <summary>Carries the player over into the next room in the middle of whatever it is doing.</summary>
        public void Warp(Vector3 to, Quaternion turn)
        {
            transform.SetPositionAndRotation(new Vector3(to.x, transform.position.y, to.z), turn * transform.rotation);
            dashDir = turn * dashDir;
            lastSafe = to;
            feedback.ClearTrail();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return; // paused: a button pressed in a menu must not also jump or dash

            invuln -= dt;
            perfectReady -= dt;
            Recharge(dt);

            // Run relative to where the camera looks (mouse aims the camera).
            var m = GameInput.Move();
            var run = Quaternion.Euler(0f, TopDownCamera.Yaw, 0f) * new Vector3(m.x, 0f, m.y);

            jumpAsked = GameInput.JumpPressed() ? 0f : jumpAsked + dt;
            if (!IsFalling && GameInput.DashPressed()) DashOrSlam(run);

            var p = transform.position;
            if (IsDashing)
            {
                float t = Mathf.Min(dt, dashLeft);
                dashLeft -= dt;
                dashAge += dt;
                p = RoomShape.Move(p, dashDir * (DashDistance / DashSeconds * t), BodyRadius);
                if (!IsDashing) feedback.StopTrail();
            }
            else if (!IsFalling)
            {
                p = RoomShape.Move(p, run * MoveSpeed * dt, BodyRadius); // slides along walls
                if (run.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(run), 1f - Mathf.Exp(-TurnSpeed * dt));
            }

            MoveVertically(ref p, dt);
            feedback.Tick(dt);
            p.y = feet + transform.localScale.y; // the capsule is 1 unit from middle to feet, before squashing
            transform.position = p;
        }

        void Recharge(float dt)
        {
            if (DashCharges >= MaxDashCharges) { rechargeTimer = 0f; return; }
            rechargeTimer += dt;
            if (rechargeTimer < DashRecharge) return;
            rechargeTimer -= DashRecharge;
            DashCharges++;
        }

        void DashOrSlam(Vector3 run)
        {
            if (IsDashing || IsSlamming || DashCharges <= 0) return;
            DashCharges--;
            if (!Grounded)
            {
                IsSlamming = true;
                verticalSpeed = -SlamSpeed;
                return;
            }
            dashDir = run.sqrMagnitude > 0.01f ? run.normalized : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            dashLeft = DashSeconds;
            dashAge = 0f;
            transform.rotation = Quaternion.LookRotation(dashDir);
            feedback.StartTrail();
        }

        void MoveVertically(ref Vector3 p, float dt)
        {
            float floor = WorldTerrain.Height(p.x, p.z);
            bool overCrack = RoomShape.CrackDistance(p.x, p.z) < 0f && !(IsDashing && DashCrossesCracks);

            if (Grounded && overCrack)
            {
                Grounded = false; // walked or dashed off the edge
                sinceGrounded = 0f;
                verticalSpeed = 0f;
                dashLeft = 0f;
                feedback.StopTrail();
            }

            if (Grounded) sinceGrounded = 0f; else sinceGrounded += dt;
            bool canJump = !IsDashing && !IsSlamming && !IsFalling && verticalSpeed <= 0f && (Grounded || sinceGrounded <= CoyoteTime);
            if (jumpAsked <= JumpBuffer && canJump)
            {
                jumpAsked = 99f;
                sinceGrounded = 99f;
                Grounded = false;
                feet = Mathf.Max(feet, floor);
                verticalSpeed = Mathf.Sqrt(2f * Gravity * JumpHeight);
            }

            if (Grounded)
            {
                feet = floor;
                if (!IsDashing && RoomShape.CrackDistance(p.x, p.z) >= SafeFromCrack) lastSafe = p;
                return;
            }

            // Half before, half after: the same jump height at every frame rate.
            float gravity = IsSlamming ? 0f : Gravity;
            feet += (verticalSpeed - gravity * dt * 0.5f) * dt;
            verticalSpeed -= gravity * dt;
            if (feet > floor + CorridorHeadroom && RoomShape.Current.PassageAt(p) != null) // bumped into a corridor's ceiling
            {
                feet = floor + CorridorHeadroom;
                verticalSpeed = Mathf.Min(verticalSpeed, 0f);
            }

            if (overCrack || IsFalling)
            {
                if (feet < floor - LedgeHelp) { IsFalling = true; IsSlamming = false; }
                if (feet < floor - FallDepth) FellIn(ref p);
                return;
            }
            if (feet > floor || verticalSpeed > 0f) return;

            feet = floor;
            Grounded = true;
            float impact = -verticalSpeed;
            verticalSpeed = 0f;
            if (IsSlamming)
            {
                IsSlamming = false;
                invuln = Mathf.Max(invuln, SlamGrace);
                GameManager.I.Spawner.Knockback(p, SlamRadius, SlamKnockback);
                feedback.Ring(new Vector3(p.x, floor, p.z), SlamRadius);
            }
            feedback.Land(impact);
        }

        void FellIn(ref Vector3 p)
        {
            Teleport(lastSafe);
            p = transform.position;
            LoseHp(FallDamage);
            invuln = InvulnAfterFall;
        }

        /// <summary>An enemy hit. Dashing and slamming ignore it; a well-timed dash turns it into a perfect dodge.</summary>
        public void TakeDamage(float amount)
        {
            if (invuln > 0f || Hp <= 0f || IsSlamming || IsFalling) return;
            if (IsDashing)
            {
                if (dashAge <= PerfectWindow && perfectReady <= 0f) PerfectDodge();
                return;
            }
            invuln = InvulnAfterHit;
            LoseHp(amount);
        }

        void PerfectDodge()
        {
            PerfectDodges++;
            perfectReady = PerfectCooldown;
            DashCharges = Mathf.Min(MaxDashCharges, DashCharges + 1);
            TimeControl.SlowFor(PerfectSlowSeconds, PerfectSlowScale);
        }

        void LoseHp(float amount)
        {
            Hp = Mathf.Max(0f, Hp - amount);
            feedback.Hurt();
            if (Hp <= 0f) GameManager.I.GameOver();
        }

        public void Heal(float amount) => Hp = Mathf.Min(MaxHp, Hp + amount);
    }
}
