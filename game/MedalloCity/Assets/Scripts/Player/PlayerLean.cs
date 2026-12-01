using UnityEngine;

namespace MedalloCity.Player
{
    /// <summary>
    /// Inclina el modelo del personaje hacia adentro de la curva cuando corre, como un corredor real.
    /// Solo mueve el modelo (el objeto que tiene el Animator), nunca el cuerpo físico, así que no
    /// afecta choques ni movimiento.
    /// La inclinación sale de la física de una curva: cuanto más rápido se va y más cerrado se gira,
    /// más se inclina. Por debajo de Lean Min Speed (caminando) no se inclina nada.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerLean : MonoBehaviour
    {
        private const float Gravity = 9.81f;
        private const float FullLeanSpeedRange = 2.5f;

        [Header("Inclinación en curvas")]
        [Tooltip("Qué parte de la inclinación 'física' se aplica. 0 = no se inclina; 1 = inclinación real, que se ve exagerada en un juego.")]
        [SerializeField, Range(0f, 1f)] private float leanAmount = 0.3f;
        [Tooltip("Inclinación máxima hacia un lado, en grados.")]
        [SerializeField, Range(0f, 45f)] private float maxLeanDegrees = 18f;
        [Tooltip("Por debajo de esta velocidad (m/s) no se inclina. Así caminando no se tuerce.")]
        [SerializeField, Min(0f)] private float leanMinSpeed = 2.5f;
        [Tooltip("Qué tan suave se entra y se sale de la inclinación (segundos). Más alto = más lento y suave.")]
        [SerializeField, Min(0.01f)] private float smoothTime = 0.12f;
        [Tooltip("Si el cuerpo se inclina hacia afuera de la curva en vez de hacia adentro, activa esto.")]
        [SerializeField] private bool invertLean;

        private CharacterController controller;
        private Transform leanTarget;
        private Quaternion baseLocalRotation;
        private float lastYaw;
        private float currentLean;
        private float leanVelocity;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();

            Animator animator = GetComponentInChildren<Animator>();
            if (animator == null)
            {
                Debug.LogWarning("PlayerLean: no se encontró un Animator en los hijos; no habrá inclinación.", this);
                enabled = false;
                return;
            }

            leanTarget = animator.transform;
            baseLocalRotation = leanTarget.localRotation;
            lastYaw = transform.eulerAngles.y;
        }

        private void OnDisable()
        {
            if (leanTarget != null)
            {
                leanTarget.localRotation = baseLocalRotation;
            }
        }

        private void LateUpdate()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
            {
                return;
            }

            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(lastYaw, yaw) / deltaTime * Mathf.Deg2Rad;
            lastYaw = yaw;

            Vector3 velocity = controller.velocity;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;

            float targetLean = 0f;
            if (controller.isGrounded)
            {
                float speedFactor = Mathf.Clamp01((speed - leanMinSpeed) / FullLeanSpeedRange);

                // Aceleración lateral de la curva (v * velocidad angular) y el ángulo que le corresponde.
                float lateralAcceleration = speed * yawRate;
                float leanDegrees = Mathf.Atan(lateralAcceleration / Gravity) * Mathf.Rad2Deg;

                // Girar a la derecha (yaw positivo) = inclinarse a la derecha = giro negativo sobre Z.
                targetLean = -leanDegrees * leanAmount * speedFactor;
                targetLean = Mathf.Clamp(targetLean, -maxLeanDegrees, maxLeanDegrees);
                if (invertLean)
                {
                    targetLean = -targetLean;
                }
            }

            currentLean = Mathf.SmoothDampAngle(currentLean, targetLean, ref leanVelocity, smoothTime);
            leanTarget.localRotation = baseLocalRotation * Quaternion.AngleAxis(currentLean, Vector3.forward);
        }
    }
}
