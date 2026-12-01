using MedalloCity.Core;
using UnityEngine;

namespace MedalloCity.Player
{
    /// <summary>
    /// Cámara en tercera persona que orbita al personaje.
    /// Gira con el mouse (mientras el cursor está capturado), con las flechas del teclado
    /// o con la palanca derecha del control.
    /// Si una pared queda entre el personaje y la cámara, la acerca para no atravesarla.
    /// Escape libera el mouse; un clic izquierdo lo vuelve a capturar.
    /// </summary>
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        [Header("Objetivo")]
        [SerializeField] private Transform target;
        [Tooltip("Altura sobre la base del personaje a la que apunta la cámara (metros).")]
        [SerializeField, Min(0f)] private float pivotHeight = 1.6f;

        [Header("Distancia")]
        [SerializeField, Min(0.1f)] private float distance = 5f;
        [SerializeField, Min(0.1f)] private float minDistance = 0.8f;

        [Header("Giro")]
        [Tooltip("Grados que gira la cámara por cada píxel que se mueve el mouse (y por su equivalente con flechas o palanca).")]
        [SerializeField, Range(0.01f, 1f)] private float degreesPerPixel = 0.1f;
        [SerializeField] private float minPitch = -20f;
        [SerializeField] private float maxPitch = 70f;

        [Header("Choques de la cámara")]
        [SerializeField, Min(0.01f)] private float collisionRadius = 0.25f;
        [SerializeField] private LayerMask collisionMask = ~0;

        private float yaw;
        private float pitch = 15f;

        /// <summary>Permite asignar el objetivo desde código (por ejemplo, desde el constructor de escenas).</summary>
        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
        }

        private void OnEnable()
        {
            yaw = transform.eulerAngles.y;
            SetCursorCaptured(true);
        }

        private void OnDisable()
        {
            SetCursorCaptured(false);
        }

        private void Update()
        {
            if (GameInput.ReleaseCursorPressed)
            {
                SetCursorCaptured(false);
            }
            else if (Cursor.lockState != CursorLockMode.Locked && GameInput.PrimaryClickPressed)
            {
                SetCursorCaptured(true);
            }
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            // Flechas y palanca giran siempre; el mouse solo cuando el cursor está capturado,
            // para que mover el mouse por el editor no gire la cámara sin querer.
            Vector2 look = GameInput.AnalogLook;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                look += GameInput.MouseLook;
            }

            yaw += look.x * degreesPerPixel;
            pitch = Mathf.Clamp(pitch - look.y * degreesPerPixel, minPitch, maxPitch);

            Vector3 pivot = target.position + Vector3.up * pivotHeight;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 backward = rotation * Vector3.back;

            float currentDistance = distance;
            if (Physics.SphereCast(
                    pivot, collisionRadius, backward, out RaycastHit hit,
                    distance, collisionMask, QueryTriggerInteraction.Ignore))
            {
                currentDistance = Mathf.Max(minDistance, hit.distance);
            }

            transform.SetPositionAndRotation(pivot + backward * currentDistance, rotation);
        }

        private static void SetCursorCaptured(bool captured)
        {
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }
    }
}
