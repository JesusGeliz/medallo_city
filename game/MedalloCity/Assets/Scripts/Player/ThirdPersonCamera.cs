using MedalloCity.Core;
using UnityEngine;

namespace MedalloCity.Player
{
    /// <summary>
    /// Cámara en tercera persona que sigue al personaje, con dos distancias:
    /// "cerca" (el encuadre normal, medido de GTA V: cámara a la altura de la cabeza y casi horizontal, pegada a la espalda;
    /// el personaje se ve de la cabeza a la cadera, un poco a la izquierda) y "lejos" (el modo medio de GTA V: se ve de cuerpo
    /// entero, de la cabeza a los pies con un poco de calle debajo, un poco a la izquierda). La tecla V, o el botón
    /// Select/View del control, cambia entre las dos con una transición suave.
    ///
    /// Campo de visión: es una constante (CameraFovDegrees). Las distancias de abajo se midieron con 60 grados; si el campo de
    /// visión es mayor, la cámara se acerca solo lo justo para que el personaje se vea del mismo tamaño y con los mismos
    /// bordes, y así se ve más paisaje.
    ///
    /// Hombro: la cámara está un poco hacia la derecha del personaje (como en GTA), así que el personaje queda a la
    /// izquierda del centro y se ve hacia dónde va. Si una pared queda a ese lado, el hombro se cierra solo.
    ///
    /// Correr: la cámara se aleja (como en GTA) hasta que el borde de abajo queda casi en los pies, y se pone un poco más
    /// alta (mira ligeramente desde arriba); al soltar el control se queda así y, al caminar, se va acercando poco a poco al
    /// encuadre normal. Todos los acercamientos y alejamientos aceleran y frenan suave (SmoothDamp).
    ///
    /// Giro: mouse (con el cursor capturado), flechas del teclado o palanca derecha del control. Al mirar hacia arriba la
    /// cámara baja girando alrededor de la cabeza del personaje (él sigue en pantalla, como en GTA) hasta un tope; si baja
    /// tanto que tocaría el piso, se acerca al personaje lo necesario (la cámara cerca llega a su tope y se inclina unos
    /// grados más; la lejana llega a ~55 grados). Hacia abajo se puede mirar casi recto (la lejana hasta ~68 grados).
    ///
    /// Se acomoda sola: mientras el personaje camina o corre y no se está girando la cámara a mano, la cámara se pone detrás
    /// de él y vuelve a una inclinación normal. Hacia adelante se acomoda con toda la fuerza; si camina de lado (al curvar)
    /// también, a la mitad, hasta quedar detrás de él. Si camina hacia la cámara, no lo persigue: lo ve de frente. Parado no se
    /// mueve. Al correr se abre un poco el campo de visión.
    ///
    /// Espacios cerrados: si una pared o un techo queda entre el personaje y la cámara, la cámara primero SUBE (mira al
    /// personaje desde arriba, como en los interiores de GTA) y, si aun así no cabe, se acerca. Se acerca de golpe (para no
    /// atravesar nada) y se aleja despacio cuando hay espacio. Si miras hacia arriba a propósito, no sube sola.
    ///
    /// Escape libera el mouse; un clic izquierdo lo vuelve a capturar.
    /// </summary>
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        // Si el personaje se "mueve" más rápido que esto entre dos cuadros, es un teletransporte (no velocidad real).
        private const float TeleportSpeed = 40f;

        // Velocidad horizontal (m/s) a la que ya se abre del todo el campo de visión.
        private const float FullRunSpeed = 6.5f;

        // Radio con el que se revisa si hay una pared entre la cabeza del personaje y el hombro de la cámara.
        private const float ShoulderProbeRadius = 0.2f;

        [Header("Objetivo")]
        [SerializeField] private Transform target;

        // CAMPO DE VISIÓN (vertical, en grados). Todas las distancias de abajo se midieron con ReferenceFovDegrees (60). Con un
        // CameraFovDegrees mayor se ve más paisaje y la cámara se acerca sola (distancia x tan(60/2) / tan(fov/2)) para que el
        // personaje conserve el mismo tamaño y los mismos bordes en pantalla. Para ver más o menos paisaje, se cambia solo
        // CameraFovDegrees (60 = como antes). Más de ~90 deforma mucho los bordes.
        private const float ReferenceFovDegrees = 60f;
        private const float CameraFovDegrees = 75f;

        // ENCUADRE. Está en el código a propósito (no en el Inspector): un valor guardado en la escena pisaría el de aquí
        // y la cámara se vería igual aunque se actualice el script. Para cambiarlo, se cambia aquí.
        //
        // Cámara cerca (la normal): distancia detrás del foco; altura del foco (centro de la pantalla) sobre los PIES del
        // personaje; y cuántos metros se corre la cámara a la derecha (el personaje queda un poco a la izquierda y el centro
        // de la pantalla queda libre para el punto de mira al apuntar).
        private const float CloseDistanceMeters = 1.35f;
        private const float CloseFocusHeightMeters = 1.3f;
        private const float CloseShoulderMeters = 0.4f;

        // Cámara lejos (modo medio de GTA V, medido de 15 capturas): el personaje mide ~44% del alto de la pantalla, con la
        // cabeza al 45% desde arriba y los pies al 90% (queda un poco de calle debajo). El centro de la pantalla cae a ~1.6 m
        // sobre los pies (casi a la altura de la cabeza) y la cámara está casi horizontal. El personaje queda a la izquierda
        // (hombro 0.37 m).
        private const float FarDistanceMeters = 3.5f;
        private const float FarFocusHeightMeters = 1.6f;
        private const float FarShoulderMeters = 0.37f;

        // Inclinación normal (grados hacia abajo) de cada cámara a la que vuelve al caminar (la lejana, casi horizontal).
        private const float NormalPitchDegrees = 2f;
        private const float FarNormalPitchDegrees = 0f;

        // Al CORRER la cámara se aleja (como en GTA) hasta que el borde de abajo de la pantalla queda casi en los pies. Al
        // soltar el control se queda así (borde en los talones) y, mientras el personaje camina, se va acercando poco a poco
        // al encuadre normal de arriba. Con el campo de visión más abierto al correr, el borde queda casi en los pies.
        private const float RunDistanceMeters = 1.8f;
        private const float RunFocusHeightMeters = 1.15f;

        // Lo mismo para la cámara lejos al correr. ESTIMADO (no hay capturas de GTA corriendo en este modo): se aleja un
        // poco y el foco baja un poco.
        private const float FarRunDistanceMeters = 4.2f;
        private const float FarRunFocusHeightMeters = 1.5f;

        // Al correr la cámara también sube un poco (grados más inclinada hacia abajo), para no verse tan horizontal.
        private const float RunPitchExtraDegrees = 8f;

        // Velocidades horizontales (m/s): desde RunSpeedThreshold se considera que corre; por debajo de WalkSpeedThreshold
        // está parado (la cámara se queda como está); en medio camina (la cámara se acerca).
        private const float RunSpeedThreshold = 4f;
        private const float WalkSpeedThreshold = 0.5f;

        // Tiempos (segundos) de suavizado: alejarse al correr (corto) y acercarse al caminar (largo). Mientras más alto, más
        // lento y suave. El movimiento acelera y frena solo (SmoothDamp), sin arranques ni paradas bruscas.
        private const float RunZoomOutSmoothTime = 0.5f;
        private const float WalkZoomInSmoothTime = 1.8f;

        // Al mirar hacia arriba la cámara baja orbitando alrededor del personaje (así él sigue en pantalla, como en GTA).
        // Cámara cerca: baja hasta LookUpOrbitLimit grados (sin meterse al piso) y después se inclina LookUpExtraDegrees más,
        // con un mínimo de MinLookUpDegrees. Cámara lejos: baja hasta FarLookUpOrbitDegrees (medido de GTA, ~55) y, si así
        // tocaría el piso, la cámara se acerca al personaje lo necesario (en GTA a ese tope queda a la mitad de distancia).
        private const float LookUpOrbitLimit = 60f;
        private const float LookUpExtraDegrees = 10f;
        private const float MinLookUpDegrees = 20f;
        private const float FarLookUpOrbitDegrees = 55f;

        // Tope de mirar hacia abajo de la cámara lejos (en GTA ~68 grados; con la cercana se usa Max Look Down Degrees).
        private const float FarMaxLookDownDegrees = 68f;

        // Acomodo automático detrás del personaje (está en el código para que la escena no lo pise).
        // RecenterRate: qué tan rápido se acomoda. RecenterMaxAngle: pasado este ángulo entre la cámara y la dirección de
        // marcha (caminar hacia la cámara) ya no lo persigue y lo ve de frente. De lado (90 grados) sí se acomoda, a la mitad
        // de fuerza, para que al curvar la cámara termine detrás del personaje.
        private const float RecenterRate = 1.6f;
        private const float RecenterMaxAngle = 120f;
        private const float RecenterFadeStartAngle = 95f;

        // Versión del encuadre; sale en la consola al darle Play para comprobar que Unity tiene el script nuevo.
        private const string FramingVersion = "cerca 1.35 m / foco 1.3 m / hombro 0.4 m; lejos (V) 3.5 m / foco 1.6 m / hombro 0.37 m, arriba 55 grados, abajo 68 grados; FOV 75 con distancia compensada (3 dic, l)";

        [Header("Cambio de cámara")]
        [Tooltip("Con cuál de las dos empieza el juego.")]
        [SerializeField] private bool startOnFarCamera;
        [Tooltip("Qué tan rápido pasa de una a otra (más alto = más rápido; 3 = un tercio de segundo aprox.).")]
        [SerializeField, Min(0.5f)] private float switchSpeed = 3f;

        [Header("Giro")]
        [Tooltip("Grados que gira la cámara por cada píxel que se mueve el mouse (y por su equivalente con flechas o palanca).")]
        [SerializeField, Range(0.01f, 1f)] private float degreesPerPixel = 0.1f;
        [Tooltip("Tope máximo para mirar hacia arriba. En la práctica el tope es menor: el punto donde la cámara deja de orbitar al personaje (más unos grados).")]
        [SerializeField, Range(0f, 89f)] private float maxLookUp = 85f;
        [Tooltip("Hasta cuántos grados se puede mirar hacia abajo con la cámara cerca (90 = recto al piso).")]
        [SerializeField, Range(0f, 89f)] private float maxLookDownDegrees = 80f;

        [Header("Se acomoda sola")]
        [SerializeField] private bool autoRecenter = true;
        [Tooltip("Segundos sin girar la cámara a mano antes de que empiece a acomodarse sola.")]
        [SerializeField, Min(0f)] private float recenterDelay = 1.5f;
        [Tooltip("Velocidad (m/s) mínima del personaje para que la cámara se acomode.")]
        [SerializeField, Min(0f)] private float recenterMinSpeed = 1f;
        [SerializeField, Min(0f)] private float pitchRecenterSpeed = 0.9f;

        [Header("Correr")]
        [Tooltip("Grados que se abre el campo de visión al correr a tope. 0 = sin efecto.")]
        [SerializeField, Range(0f, 25f)] private float runFovBoost = 8f;

        [Header("Choques de la cámara")]
        [Tooltip("Margen entre la cámara y las paredes, en metros.")]
        [SerializeField, Min(0.05f)] private float clearance = 0.35f;
        [Tooltip("Lo más cerca del foco que puede quedar la cámara en un hueco angosto.")]
        [SerializeField, Min(0f)] private float minCameraDistance = 0.3f;
        [Tooltip("Qué tan rápido se vuelve a alejar cuando hay espacio (más alto = más rápido).")]
        [SerializeField, Min(0.1f)] private float returnSpeed = 4f;
        [Tooltip("Cuántos grados puede subir la cámara sola en un espacio cerrado para no acercarse tanto. 0 = nunca sube, solo se acerca.")]
        [SerializeField, Range(0f, 60f)] private float maxSqueezeLift = 30f;
        [SerializeField] private LayerMask collisionMask = ~0;

        private Camera cam;
        private float baseFov;
        private float originalFov;

        private float yaw;
        private float pitch = 2f;
        private float timeSinceLook;

        private bool isFar;
        private float farBlend;
        private float farBlendVelocity;

        private bool hasPose;
        private float currentDistance;
        private float currentShoulder;
        private float squeezeLift;

        // 0 = encuadre normal (cerca); 1 = encuadre de correr (más lejos).
        private float runBlend;
        private float runBlendVelocity;

        private bool hasLastPosition;
        private Vector3 lastPosition;
        private float smoothedSpeed;

        // Si el objetivo tiene CharacterController, de ahí se saca dónde están sus pies: el origen del jugador es el centro
        // de la cápsula (a ~1 m del piso), no los pies.
        private CharacterController targetController;

        /// <summary>Verdadero si está puesta la cámara lejos; falso si está la cámara cerca.</summary>
        public bool IsFar
        {
            get { return isFar; }
        }

        /// <summary>Permite asignar el objetivo desde código (por ejemplo, desde el constructor de escenas).</summary>
        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            targetController = target != null ? target.GetComponent<CharacterController>() : null;
            hasPose = false;
            hasLastPosition = false;
        }

        private void Awake()
        {
            cam = GetComponent<Camera>();
            if (cam != null)
            {
                originalFov = cam.fieldOfView;
            }

            baseFov = CameraFovDegrees;
        }

        private void OnEnable()
        {
            targetController = target != null ? target.GetComponent<CharacterController>() : null;
            Debug.Log("[ThirdPersonCamera] encuadre: " + FramingVersion);
            yaw = transform.eulerAngles.y;
            isFar = startOnFarCamera;
            farBlend = isFar ? 1f : 0f;
            farBlendVelocity = 0f;
            squeezeLift = 0f;
            runBlend = 0f;
            runBlendVelocity = 0f;
            hasPose = false;
            hasLastPosition = false;
            if (cam != null)
            {
                cam.fieldOfView = baseFov;
            }

            SetCursorCaptured(true);
        }

        private void OnDisable()
        {
            SetCursorCaptured(false);
            if (cam != null)
            {
                cam.fieldOfView = originalFov;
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
            pitch = Mathf.Clamp(pitch - look.y * degreesPerPixel, -maxLookUp, maxLookDownDegrees);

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

            // Correr aleja la cámara; parado la deja como está; caminar la va acercando poco a poco. Se usa SmoothDamp para que
            // acelere y frene suave (sin cambios bruscos de velocidad al cruzar los umbrales de velocidad).
            float runTarget = runBlend;
            if (smoothedSpeed >= RunSpeedThreshold)
            {
                runTarget = 1f;
            }
            else if (smoothedSpeed >= WalkSpeedThreshold)
            {
                runTarget = 0f;
            }

            float runSmoothTime = smoothedSpeed >= RunSpeedThreshold ? RunZoomOutSmoothTime : WalkZoomInSmoothTime;
            runBlend = Mathf.Clamp01(Mathf.SmoothDamp(runBlend, runTarget, ref runBlendVelocity, runSmoothTime, Mathf.Infinity, dt));

            // Cámara cerca <-> lejos, con transición suave (también si se cambia a mitad de camino).
            farBlend = Mathf.Clamp01(Mathf.SmoothDamp(farBlend, isFar ? 1f : 0f, ref farBlendVelocity, 0.5f / switchSpeed, Mathf.Infinity, dt));
            float blend = farBlend;
            float runSmooth = runBlend;

            // La cámara se acomoda sola detrás del personaje mientras este se mueve y no se está girando a mano.
            if (autoRecenter && timeSinceLook >= recenterDelay && speed > recenterMinSpeed)
            {
                float targetYaw = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
                float difference = Mathf.DeltaAngle(yaw, targetYaw);
                float absDifference = Mathf.Abs(difference);

                // Si el personaje va hacia la cámara, no se la gira: lo ve de frente. De lado sí se acomoda (más suave).
                if (absDifference < RecenterMaxAngle)
                {
                    float speedFactor = Mathf.Lerp(0.5f, 1f, Mathf.InverseLerp(recenterMinSpeed, 6f, smoothedSpeed));
                    float sideFactor = Mathf.Lerp(1f, 0.5f, Mathf.Clamp01(absDifference / 90f));
                    float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RecenterFadeStartAngle, RecenterMaxAngle, absDifference));
                    float weight = sideFactor * fadeOut;
                    float normalPitch = Mathf.Lerp(NormalPitchDegrees, FarNormalPitchDegrees, blend);
                    yaw += difference * (1f - Mathf.Exp(-RecenterRate * speedFactor * weight * dt));
                    pitch = Mathf.Lerp(pitch, normalPitch, 1f - Mathf.Exp(-pitchRecenterSpeed * speedFactor * dt));
                }
            }

            // Las distancias se midieron con un campo de visión de ReferenceFovDegrees (más el abre-FOV de correr). Con otro
            // campo de visión se escalan para que el personaje conserve el mismo tamaño en pantalla: distancia x tan(FOV de
            // referencia / 2) / tan(FOV actual / 2). La altura del foco y el hombro son medidas del mundo en el plano del
            // personaje y no cambian.
            float fovScale = 1f;
            if (cam != null)
            {
                float currentFov = cam.fieldOfView;
                float runBoostApplied = currentFov - baseFov;
                float referenceFov = ReferenceFovDegrees + runBoostApplied;
                fovScale = Mathf.Tan(referenceFov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(currentFov * 0.5f * Mathf.Deg2Rad);
            }

            // Distancia y altura del foco de cada cámara (con su encuadre de correr), y mezcla entre las dos.
            float closeDistance = Mathf.Lerp(CloseDistanceMeters, RunDistanceMeters, runSmooth) * fovScale;
            float closeFocusHeight = Mathf.Lerp(CloseFocusHeightMeters, RunFocusHeightMeters, runSmooth);
            float farDistance = Mathf.Lerp(FarDistanceMeters, FarRunDistanceMeters, runSmooth) * fovScale;
            float farFocusHeight = Mathf.Lerp(FarFocusHeightMeters, FarRunFocusHeightMeters, runSmooth);

            float desiredDistance = Mathf.Lerp(closeDistance, farDistance, blend);
            float focusHeight = Mathf.Lerp(closeFocusHeight, farFocusHeight, blend);
            float desiredShoulder = Mathf.Lerp(CloseShoulderMeters, FarShoulderMeters, blend);

            // Foco sobre el personaje, pegado a él (sin retraso en la altura: si la cámara se queda atrás al saltar,
            // el salto se ve exagerado en la pantalla).
            // La altura del foco se mide desde los pies (no desde el origen del jugador, que está en el centro de la cápsula).
            Vector3 feet = new Vector3(position.x, FeetHeight(position), position.z);
            Vector3 head = feet + Vector3.up * focusHeight;

            // Cuánto puede bajar la cámara cerca orbitando al mirar hacia arriba sin meterse al piso. La cámara lejos baja
            // hasta FarLookUpOrbitDegrees y se acerca al personaje si hace falta para no tocar el piso (ver más abajo).
            float closeGroundRoom = Mathf.Clamp01((closeFocusHeight - clearance - 0.05f) / closeDistance);
            float closeOrbitBelow = Mathf.Min(LookUpOrbitLimit, Mathf.Asin(closeGroundRoom) * Mathf.Rad2Deg);
            float orbitBelow = Mathf.Lerp(closeOrbitBelow, FarLookUpOrbitDegrees, blend);

            // Topes de mirar hacia arriba y hacia abajo. Cambian suave, porque dependen de cerca/lejos/correr suaves.
            float closeLookUpLimit = Mathf.Min(maxLookUp, Mathf.Max(closeOrbitBelow + LookUpExtraDegrees, MinLookUpDegrees));
            float lookUpLimit = Mathf.Lerp(closeLookUpLimit, Mathf.Min(maxLookUp, FarLookUpOrbitDegrees), blend);
            float lookDownLimit = Mathf.Lerp(maxLookDownDegrees, Mathf.Min(maxLookDownDegrees, FarMaxLookDownDegrees), blend);
            pitch = Mathf.Clamp(pitch, -lookUpLimit, lookDownLimit);

            // Hombro: la cámara se corre hacia un lado del personaje. Si hay una pared de ese lado, se cierra el hombro.
            Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            float allowedShoulder = desiredShoulder;
            if (Mathf.Abs(desiredShoulder) > 0.01f)
            {
                Vector3 shoulderDirection = right * Mathf.Sign(desiredShoulder);
                if (Physics.SphereCast(
                        head, ShoulderProbeRadius, shoulderDirection, out RaycastHit shoulderHit,
                        Mathf.Abs(desiredShoulder), collisionMask, QueryTriggerInteraction.Ignore))
                {
                    allowedShoulder = Mathf.Max(0f, shoulderHit.distance - 0.05f) * Mathf.Sign(desiredShoulder);
                }
            }

            if (!hasPose || Mathf.Abs(allowedShoulder) < Mathf.Abs(currentShoulder))
            {
                currentShoulder = allowedShoulder;
            }
            else
            {
                currentShoulder = Mathf.Lerp(currentShoulder, allowedShoulder, 1f - Mathf.Exp(-returnSpeed * dt));
            }

            Vector3 focus = head + right * currentShoulder;

            // Al correr la cámara se inclina un poco más hacia abajo (queda más alta y mira desde arriba).
            float basePitch = pitch + RunPitchExtraDegrees * runSmooth;

            // Espacios cerrados: si a la inclinación normal la cámara no cabe detrás del personaje, sube (mira desde
            // arriba) antes de acercarse. Si el jugador mira hacia arriba a propósito, no se toca.
            float targetLift = 0f;
            if (maxSqueezeLift > 0f && basePitch >= -orbitBelow)
            {
                float flatAngle = Mathf.Max(basePitch, -orbitBelow);
                float flatDistance = Mathf.Min(desiredDistance, GroundLimitedDistance(focusHeight, flatAngle, desiredDistance));
                Vector3 flatBackward = Quaternion.Euler(flatAngle, yaw, 0f) * Vector3.back;
                float freeDistance = FreeDistance(focus, flatBackward, flatDistance);
                float squeeze = 1f - freeDistance / flatDistance;
                targetLift = maxSqueezeLift * Mathf.Clamp01((squeeze - 0.15f) / 0.6f);
            }

            float liftSpeed = targetLift > squeezeLift ? 6f : 2f;
            squeezeLift = Mathf.Lerp(squeezeLift, targetLift, 1f - Mathf.Exp(-liftSpeed * dt));

            float effectivePitch = Mathf.Min(basePitch + squeezeLift, lookDownLimit);

            // Al mirar hacia arriba la cámara no baja más de orbitBelow bajo la horizontal; solo se inclina el resto.
            float orbitAngle = Mathf.Max(effectivePitch, -orbitBelow);
            Quaternion rotation = Quaternion.Euler(effectivePitch, yaw, 0f);
            Vector3 backward = Quaternion.Euler(orbitAngle, yaw, 0f) * Vector3.back;

            // Si la cámara baja tanto que tocaría el piso, se acerca al personaje lo necesario (como en GTA al mirar arriba).
            float targetDistance = Mathf.Min(desiredDistance, GroundLimitedDistance(focusHeight, orbitAngle, desiredDistance));

            // Si algo queda entre el foco y la cámara, la cámara se acerca de golpe; cuando hay espacio, se vuelve a
            // alejar despacio.
            float allowedDistance = FreeDistance(focus, backward, targetDistance);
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

        // Distancia máxima de la cámara al foco para que, con la cámara debajo de la horizontal (angle negativo, en grados),
        // no quede más abajo de 'clearance' sobre los pies. Con la cámara a la horizontal o por encima no limita.
        private float GroundLimitedDistance(float focusHeight, float angleDegrees, float fallback)
        {
            if (angleDegrees >= -0.5f)
            {
                return fallback;
            }

            float sine = Mathf.Sin(-angleDegrees * Mathf.Deg2Rad);
            float room = Mathf.Max(0f, focusHeight - clearance - 0.05f);
            return Mathf.Max(minCameraDistance, room / sine);
        }

        // Altura (y del mundo) de los pies del objetivo.
        private float FeetHeight(Vector3 position)
        {
            if (targetController == null)
            {
                return position.y;
            }

            float scaleY = Mathf.Abs(target.lossyScale.y);
            return position.y + (targetController.center.y - targetController.height * 0.5f) * scaleY;
        }

        // Cuánto espacio libre hay desde 'origin' en la dirección dada, hasta maxDistance (entre minCameraDistance y maxDistance).
        private float FreeDistance(Vector3 origin, Vector3 direction, float maxDistance)
        {
            if (Physics.SphereCast(
                    origin, clearance, direction, out RaycastHit hit,
                    maxDistance, collisionMask, QueryTriggerInteraction.Ignore))
            {
                return Mathf.Clamp(hit.distance, minCameraDistance, maxDistance);
            }

            return maxDistance;
        }

        private static void SetCursorCaptured(bool captured)
        {
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }
    }
}
