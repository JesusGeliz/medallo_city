using MedalloCity.Core;
using UnityEngine;

namespace MedalloCity.Player
{
    /// <summary>
    /// Cámara en tercera persona que sigue al personaje, con dos distancias:
    /// "cerca" (pegada al personaje) y "lejos" (más alejada). La tecla V, o el botón Select/View del control,
    /// cambia entre las dos con una transición suave.
    ///
    /// Giro: mouse (con el cursor capturado), flechas del teclado o palanca derecha del control. Se puede
    /// mirar casi hasta el cielo: al mirar hacia arriba la cámara no se mete al suelo, se queda baja detrás
    /// del personaje y solo se inclina.
    ///
    /// Se acomoda sola, como en los juegos de mundo abierto: mientras el personaje camina o corre y no se está
    /// girando la cámara a mano, se va poniendo detrás de él y vuelve a una inclinación normal. Parado no se mueve.
    /// Al correr se abre un poco el campo de visión.
    ///
    /// Espacios cerrados: la cámara parte de un foco sobre el personaje (a la altura del pecho). Si una pared, un techo o una
    /// estructura queda entre ese foco y la cámara, la cámara se acerca sola (de golpe, para no atravesar
    /// nada) y cuando hay espacio se aleja de nuevo despacio. En un hueco muy angosto queda casi sobre la cabeza.
    ///
    /// Escape libera el mouse; un clic izquierdo lo vuelve a capturar.
    /// </summary>
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        // Si el personaje se "mueve" más rápido que esto entre dos cuadros, es un teletransporte (no velocidad real).
        private const float TeleportSpeed = 40f;

        // Velocidad horizontal (m/s) a la que ya se abre del todo el campo de visión.
        private const float FullRunSpeed = 6.5f;

        [Header("Objetivo")]
        [SerializeField] private Transform target;

        [Header("Cámara cerca")]
        [Tooltip("Distancia detrás del foco, en metros.")]
        [SerializeField, Min(0.5f)] private float nearDistance = 3.2f;
        [Tooltip("Altura a la que apunta la cámara sobre la base del personaje (más o menos el pecho), en metros. Más bajo = se ven más las piernas.")]
        [SerializeField, Min(0f)] private float nearFocusHeight = 1.2f;

        [Header("Cámara lejos")]
        [SerializeField, Min(0.5f)] private float farDistance = 6f;
        [SerializeField, Min(0f)] private float farFocusHeight = 1.3f;

        [Header("Cambio de cámara")]
        [Tooltip("Con cuál de las dos empieza el juego.")]
        [SerializeField] private bool startFar = true;
        [Tooltip("Qué tan rápido pasa de una a otra (1 = un segundo).")]
        [SerializeField, Min(0.5f)] private float switchSpeed = 3f;

        [Header("Giro")]
        [Tooltip("Grados que gira la cámara por cada píxel que se mueve el mouse (y por su equivalente con flechas o palanca).")]
        [SerializeField, Range(0.01f, 1f)] private float degreesPerPixel = 0.1f;
        [Tooltip("Hasta cuántos grados se puede mirar hacia arriba (90 = recto al cielo).")]
        [SerializeField, Range(0f, 89f)] private float maxLookUp = 85f;
        [SerializeField, Range(0f, 89f)] private float maxLookDown = 70f;
        [Tooltip("Cuántos grados puede bajar la cámara bajo la horizontal al mirar hacia arriba. Más allá solo se inclina.")]
        [SerializeField, Range(0f, 45f)] private float lowestOrbit = 8f;

        [Header("Se acomoda sola")]
        [SerializeField] private bool autoRecenter = true;
        [Tooltip("Segundos sin girar la cámara a mano antes de que empiece a acomodarse sola.")]
        [SerializeField, Min(0f)] private float recenterDelay = 1.5f;
        [Tooltip("Velocidad (m/s) mínima del personaje para que la cámara se acomode.")]
        [SerializeField, Min(0f)] private float recenterMinSpeed = 1f;
        [Tooltip("Qué tan rápido se pone detrás del personaje (más alto = más rápido).")]
        [SerializeField, Min(0f)] private float recenterSpeed = 1f;
        [Tooltip("Solo se acomoda si el personaje va más o menos hacia adelante de la cámara (hasta estos grados de diferencia). Si va de lado o hacia atrás, la cámara no lo persigue.")]
        [SerializeField, Range(10f, 120f)] private float recenterMaxAngle = 60f;
        [Tooltip("Inclinación normal (grados hacia abajo) a la que vuelve al caminar. Más baja = cámara más baja y más atrás.")]
        [SerializeField, Range(-20f, 45f)] private float restingPitch = 6f;
        [SerializeField, Min(0f)] private float pitchRecenterSpeed = 0.9f;

        [Header("Correr")]
        [Tooltip("Grados que se abre el campo de visión al correr a tope. 0 = sin efecto.")]
        [SerializeField, Range(0f, 25f)] private float runFovBoost = 8f;

        [Header("Choques de la cámara")]
        [Tooltip("Margen entre la cámara y las paredes, en metros.")]
        [SerializeField, Min(0.05f)] private float clearance = 0.35f;
        [Tooltip("Lo más cerca del foco que puede quedar la cámara en un hueco angosto.")]
        [SerializeField, Min(0f)] private float minDistance = 0.2f;
        [Tooltip("Qué tan rápido se vuelve a alejar cuando hay espacio (más alto = más rápido).")]
        [SerializeField, Min(0.1f)] private float returnSpeed = 4f;
        [SerializeField] private LayerMask collisionMask = ~0;

        private Camera cam;
        private float baseFov;

        private float yaw;
        private float pitch = 8f;
        private float timeSinceLook;

        private bool isFar = true;
        private float farBlend = 1f;

        private bool hasPose;
        private float currentDistance;

        private bool hasLastPosition;
        private Vector3 lastPosition;
        private float smoothedSpeed;

        /// <summary>Verdadero si está puesta la cámara lejos; falso si está la cámara cerca.</summary>
        public bool IsFar
        {
            get { return isFar; }
        }

        /// <summary>Permite asignar el objetivo desde código (por ejemplo, desde el constructor de escenas).</summary>
        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            hasPose = false;
            hasLastPosition = false;
        }

        private void Awake()
        {
            cam = GetComponent<Camera>();
            if (cam != null)
            {
                baseFov = cam.fieldOfView;
            }
        }

        private void OnEnable()
        {
            yaw = transform.eulerAngles.y;
            isFar = startFar;
            farBlend = isFar ? 1f : 0f;
            hasPose = false;
            hasLastPosition = false;
            SetCursorCaptured(true);
        }

        private void OnDisable()
        {
            SetCursorCaptured(false);
            if (cam != null)
            {
                cam.fieldOfView = baseFov;
            }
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

            if (GameInput.CameraTogglePressed)
            {
                isFar = !isFar;
            }
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            float dt = Time.deltaTime;

            // Flechas y palanca giran siempre; el mouse solo cuando el cursor está capturado,
            // para que mover el mouse por el editor no gire la cámara sin querer.
            Vector2 look = GameInput.AnalogLook;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                look += GameInput.MouseLook;
            }

            if (look.sqrMagnitude > 0.0001f)
            {
                timeSinceLook = 0f;
            }
            else
            {
                timeSinceLook += dt;
            }

            yaw += look.x * degreesPerPixel;
            pitch = Mathf.Clamp(pitch - look.y * degreesPerPixel, -maxLookUp, maxLookDown);

            // Velocidad horizontal del personaje, medida con su posición.
            Vector3 position = target.position;
            Vector3 velocity = Vector3.zero;
            if (hasLastPosition && dt > 0f)
            {
                velocity = new Vector3(position.x - lastPosition.x, 0f, position.z - lastPosition.z) / dt;
                if (velocity.magnitude > TeleportSpeed)
                {
                    velocity = Vector3.zero;
                }
            }

            lastPosition = position;
            hasLastPosition = true;
            float speed = velocity.magnitude;
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, speed, 1f - Mathf.Exp(-8f * dt));

            // La cámara se acomoda sola detrás del personaje mientras este se mueve y no se está girando a mano.
            if (autoRecenter && timeSinceLook >= recenterDelay && speed > recenterMinSpeed)
            {
                float targetYaw = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
                float difference = Mathf.DeltaAngle(yaw, targetYaw);
                float absDifference = Mathf.Abs(difference);

                // Si el personaje va de lado o hacia la cámara, no se la gira: se queda donde está.
                if (absDifference < recenterMaxAngle)
                {
                    float speedFactor = Mathf.InverseLerp(recenterMinSpeed, 6f, smoothedSpeed);
                    float weight = 1f - absDifference / recenterMaxAngle;
                    yaw += difference * (1f - Mathf.Exp(-recenterSpeed * speedFactor * weight * dt));
                    pitch = Mathf.Lerp(pitch, restingPitch, 1f - Mathf.Exp(-pitchRecenterSpeed * speedFactor * dt));
                }
            }

            // Cámara cerca <-> lejos, con transición suave.
            farBlend = Mathf.MoveTowards(farBlend, isFar ? 1f : 0f, switchSpeed * dt);
            float blend = Mathf.SmoothStep(0f, 1f, farBlend);
            float desiredDistance = Mathf.Lerp(nearDistance, farDistance, blend);
            float focusHeight = Mathf.Lerp(nearFocusHeight, farFocusHeight, blend);

            // Foco sobre el personaje, pegado a él (sin retraso en la altura: si la cámara se queda atrás al saltar,
            // el salto se ve exagerado en la pantalla).
            Vector3 focus = position + Vector3.up * focusHeight;

            // Al mirar hacia arriba la cámara no baja más de lowestOrbit bajo la horizontal (así no se mete al suelo);
            // solo se inclina el resto.
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 backward = Quaternion.Euler(Mathf.Max(pitch, -lowestOrbit), yaw, 0f) * Vector3.back;

            // Espacios cerrados: si algo queda entre el foco y la cámara, la cámara se acerca de golpe; cuando hay
            // espacio, se vuelve a alejar despacio.
            float allowedDistance = desiredDistance;
            if (Physics.SphereCast(
                    focus, clearance, backward, out RaycastHit hit,
                    desiredDistance, collisionMask, QueryTriggerInteraction.Ignore))
            {
                allowedDistance = Mathf.Clamp(hit.distance, minDistance, desiredDistance);
            }

            if (!hasPose)
            {
                currentDistance = allowedDistance;
            }
            else if (allowedDistance < currentDistance)
            {
                currentDistance = allowedDistance;
            }
            else
            {
                currentDistance = Mathf.Lerp(currentDistance, allowedDistance, 1f - Mathf.Exp(-returnSpeed * dt));
            }

            hasPose = true;
            transform.SetPositionAndRotation(focus + backward * currentDistance, rotation);

            // Al correr se abre un poco el campo de visión.
            if (cam != null && runFovBoost > 0f)
            {
                float targetFov = baseFov + runFovBoost * Mathf.InverseLerp(2f, FullRunSpeed, smoothedSpeed);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-4f * dt));
            }
        }

        private static void SetCursorCaptured(bool captured)
        {
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }
    }
}
