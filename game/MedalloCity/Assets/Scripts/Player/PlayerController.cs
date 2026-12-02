using MedalloCity.Core;
using UnityEngine;

namespace MedalloCity.Player
{
    /// <summary>Tipo de salto que empieza el personaje, para elegir su animación y sus tiempos.</summary>
    public enum JumpKind
    {
        /// <summary>Salto en el sitio: sin intención de moverse.</summary>
        InPlace,

        /// <summary>Salto hacia adelante: hay intención de moverse (caminando).</summary>
        Forward,

        /// <summary>Salto corriendo: hay intención de moverse y se está corriendo.</summary>
        Running
    }

    /// <summary>
    /// Movimiento del personaje en tercera persona: caminar, correr, saltar y agacharse.
    /// "Adelante" es hacia donde mira la cámara, y el personaje gira hacia donde se mueve.
    /// Usa CharacterController, que ya maneja choques con paredes y escalones.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : MonoBehaviour
    {
        // Pequeña velocidad hacia abajo que mantiene al personaje pegado al piso.
        private const float GroundedStickVelocity = -2f;

        // Por debajo de este valor se considera que no hay intención de moverse.
        private const float MinInputSqrMagnitude = 0.0001f;

        // Tiempo mínimo en el aire antes de aceptar que ya aterrizó. Evita confundir
        // el cuadro del despegue (todavía "en el piso") con un aterrizaje.
        private const float MinAirTimeBeforeLanding = 0.1f;

        // Velocidad (m/s) por encima de la cual el personaje describe curvas al cambiar de dirección.
        // Por debajo (arrancando de quieto o casi quieto) la velocidad cambia en línea recta.
        private const float CurveMinSpeed = 0.3f;

        // Diferencia de ángulo (grados) por debajo de la cual un giro no frena nada.
        private const float CurveBrakeStartAngle = 20f;

        // Cuando la palanca apunta casi al lado contrario de la dirección de avance (diferencia mayor que
        // este ángulo), el sentido de giro (izquierda o derecha) se fija y no cambia hasta que la
        // diferencia baje de CurveTurnReleaseAngle. Cerca de 180 grados el sentido real cambia por
        // variaciones mínimas de la palanca, y sin esto la dirección de avance gira un cuadro a un lado
        // y al siguiente al otro, sin llegar a dar la vuelta.
        private const float CurveTurnLockAngle = 135f;
        private const float CurveTurnReleaseAngle = 90f;

        // Margen (m/s) para comparar velocidades sin que un redondeo cambie el resultado.
        private const float SpeedEpsilon = 0.01f;

        // Cuánto tiene que subir la intensidad de correr de un cuadro al siguiente para contar como
        // una petición nueva de correr (un golpe a A, o pulsar correr en el teclado).
        private const float RunRisingEpsilon = 0.001f;

        // Frenar caminando: el frenado animado solo cuenta si se suelta la palanca a una velocidad que no
        // pasa de la de caminar más este margen (m/s). Más rápido es frenar desde la carrera.
        private const float StopWalkSpeedMargin = 0.5f;

        // Trote al frenar corriendo: la caída de velocidad (m/s por segundo) se suaviza con este
        // tiempo (s); el trote entra cuando la caída suavizada pasa de RunDecelEnterRate durante al menos
        // RunDecelEnterDelay segundos (así una palanca que solo cruza el centro al invertir la dirección
        // no lo activa) y sale cuando baja de RunDecelStayRate. Solo cuenta si la palanca está suelta o
        // apunta casi hacia donde se va (diferencia menor que RunDecelMaxAngle grados): un giro cerrado
        // frenando no es trote.
        private const float RunDecelSmoothTime = 0.1f;
        private const float RunDecelEnterRate = 0.8f;
        private const float RunDecelEnterDelay = 0.15f;
        private const float RunDecelStayRate = 0.2f;
        private const float RunDecelMaxAngle = 45f;

        // Después de aterrizar de un salto corriendo la velocidad es la del aire (runningJumpMaxSpeed), por
        // debajo de runDecelEnterSpeed y bajando con la frenada suave: para que el trote al frenar igual entre,
        // la velocidad de entrada baja a runningJumpMaxSpeed menos este margen (m/s) y la espera de entrada
        // se acorta a PostJumpDecelEnterDelay segundos (si no, el cuerpo bajaría del umbral antes de cumplirla).
        private const float PostJumpDecelEnterMargin = 0.5f;
        private const float PostJumpDecelEnterDelay = 0.05f;

        // Trote de arranque al acelerar de caminar a correr: solo cuenta si la dirección de avance y la de
        // la palanca difieren menos que este ángulo (un giro cerrado no es arranque), y entra después de
        // estar este tiempo (s) seguido por encima de la velocidad de entrada (así un golpe suelto a A, que
        // sube la velocidad un instante, no lo activa).
        private const float RunAccelMaxAngle = 45f;
        private const float RunAccelEnterDelay = 0.15f;

        // Segundos que se espera a que el Animator entre al estado del giro de 180 antes de
        // dar el giro por terminado. Entre el trigger y el cambio de estado pasan unos cuadros.
        private const float TurnEntryGrace = 0.2f;

        // Tope de seguridad: el giro de 180 nunca dura más que esto, pase lo que pase en el Animator.
        private const float TurnMaxDuration = 2.5f;

        // Margen (m) extra al comprobar si hay techo encima antes de levantarse.
        private const float StandUpClearance = 0.05f;

        [Header("Referencias")]
        [Tooltip("Cámara que define hacia dónde es 'adelante'. Si queda vacía se usa la cámara principal.")]
        [SerializeField] private Transform cameraTransform;

        [Header("Movimiento (metros por segundo)")]
        [SerializeField, Min(0f)] private float walkSpeed = 1.5f;
        [SerializeField, Min(0f)] private float runSpeed = 6.5f;
        [Tooltip("Qué tan rápido alcanza la velocidad deseada (m/s por segundo). Más alto = respuesta más seca. También se usa para frenar.")]
        [SerializeField, Min(0f)] private float acceleration = 40f;
        [Tooltip("Qué tan rápido sube de caminar a correr (m/s por segundo). Primero arranca caminando y luego acelera hasta correr: con 3.5 tarda más o menos 1.4 segundos. Más bajo = arranque más lento; más alto = más seco. También se usa después del giro de 180.")]
        [SerializeField, Min(0.1f)] private float runAcceleration = 3.5f;
        [Tooltip("Qué tan rápido gira el cuerpo hacia donde va o hacia donde apunta la palanca (grados por segundo). En curvas el cuerpo sigue a la dirección de avance con esta rapidez.")]
        [SerializeField, Min(0f)] private float turnSpeedDegrees = 720f;

        [Header("Curvas (caminando y corriendo)")]
        [Tooltip("Caminando: qué tan rápido gira la dirección de avance al cambiar de lado (grados por segundo). Más bajo = curva más abierta y más pasos; más alto = curva más cerrada. Con 150 y paso de caminar, dar la vuelta completa son unos 2 o 3 pasos.")]
        [SerializeField, Min(1f)] private float walkCurveTurnDegrees = 150f;
        [Tooltip("Qué tan rápido gira la dirección de la carrera a máxima velocidad (grados por segundo). Más bajo = curvas más abiertas. Entre caminar y correr se mezcla con Walk Curve Turn Degrees.")]
        [SerializeField, Min(1f)] private float runTurnSpeedDegrees = 200f;
        [Tooltip("Solo corriendo: en un giro muy cerrado la velocidad baja a esta fracción (0 a 1) de la deseada: el personaje frena, gira y vuelve a acelerar al salir de la curva. 1 = no frena. Caminando no frena.")]
        [SerializeField, Range(0f, 1f)] private float sharpTurnSpeedFactor = 0.4f;
        [Tooltip("Diferencia de ángulo (grados) entre hacia dónde va y hacia dónde quiere ir, a partir de la cual el giro frena al máximo (Sharp Turn Speed Factor).")]
        [SerializeField, Range(30f, 180f)] private float sharpTurnAngle = 120f;

        [Header("Giro de 180 grados corriendo")]
        [Tooltip("Velocidad mínima (m/s) para que, al empujar hacia el lado contrario, dé la vuelta con la animación Running Turn 180. Por debajo gira con las curvas normales.")]
        [SerializeField, Min(0f)] private float turnAroundMinSpeed = 4.5f;
        [Tooltip("Diferencia de ángulo (grados) entre hacia dónde corre y hacia dónde se empuja a partir de la cual da la vuelta con la animación. Más bajo = la usa en giros menos cerrados.")]
        [SerializeField, Range(90f, 180f)] private float turnAroundAngle = 140f;
        [Tooltip("Solo se usa si el Animator no tiene el estado Running Turn 180: duración del giro en segundos. Normalmente el giro dura lo que dura la animación.")]
        [SerializeField, Min(0.1f)] private float turnAroundDuration = 0.67f;
        [Tooltip("Segundos desde que empieza el giro hasta que el cuerpo empieza a girar.")]
        [SerializeField, Min(0f)] private float turnRotationDelay = 0.05f;
        [Tooltip("Segundos que tarda el cuerpo en dar la vuelta completa. Más alto = giro más lento. La animación dura unos 0.67 s (dividido por la velocidad del clip en el Animator).")]
        [SerializeField, Min(0.05f)] private float turnRotationDuration = 0.5f;
        [Tooltip("Qué tan fuerte frena el cuerpo al empezar el giro, hasta paso de caminar (m/s por segundo). Durante la vuelta avanza caminando hacia donde mira.")]
        [SerializeField, Min(0f)] private float turnAroundBraking = 25f;
        [Tooltip("Segundos después de un giro en los que no se acepta otro.")]
        [SerializeField, Min(0f)] private float turnAroundCooldown = 0.4f;
        [Tooltip("Marca esta casilla si el pie de apoyo patina en los giros hacia los dos lados: intercambia qué clip (original o espejo) se usa para cada lado.")]
        [SerializeField] private bool swapTurnClips;

        [Header("Agacharse")]
        [Tooltip("Velocidad (m/s) al caminar agachado. El clip Crouched Walking del Animator está en 1, así que con 1 los pasos coinciden con el avance.")]
        [SerializeField, Min(0f)] private float crouchSpeed = 1f;
        [Tooltip("Agachado: qué tan rápido arranca y frena el cuerpo al caminar (m/s por segundo). Más bajo = el paso de quieto a caminar agachado es más fluido; más alto = más seco. Con 4 llega a la velocidad de caminar agachado en un cuarto de segundo. Va junto con Crouch Speed Damp Time del Player Animation Driver.")]
        [SerializeField, Min(0.1f)] private float crouchAcceleration = 4f;
        [Tooltip("Agachado: qué tan rápido gira la dirección de avance y el cuerpo al cambiar de dirección (grados por segundo). Reemplaza a Walk Curve Turn Degrees y a Turn Speed Degrees mientras se camina agachado. Más alto = curva más cerrada y giro más rápido; más bajo = más abierta. Con 360 dar la vuelta completa tarda más o menos medio segundo.")]
        [SerializeField, Min(1f)] private float crouchCurveTurnDegrees = 360f;
        [Tooltip("Si está marcada, el cuerpo de colisión se achica al agacharse (cabe bajo techos bajos y se comprueba techo al levantarse). En las pruebas, Unity reacomoda entonces la raíz de Player unos 10 cm y la cámara da un salto. Desmarcada: el cuerpo no cambia de tamaño y la cámara no salta.")]
        [SerializeField] private bool shrinkColliderWhenCrouching;
        [Tooltip("Solo si Shrink Collider When Crouching está marcada: altura del cuerpo agachado (colisión) como fracción de la altura de pie.")]
        [SerializeField, Range(0.4f, 0.9f)] private float crouchHeightFraction = 0.65f;
        [Tooltip("Velocidad (m/s) por debajo de la cual, al pulsar agacharse, se agacha. Si se va más rápido, primero frena poco a poco y luego se agacha.")]
        [SerializeField, Min(0f)] private float crouchStartMaxSpeed = 2f;
        [Tooltip("Qué tan fuerte frena (m/s por segundo) al pulsar agacharse corriendo. Más bajo = frenada más larga. Con 12, de correr a tope hasta agacharse tarda más o menos 0.4 segundos.")]
        [SerializeField, Min(1f)] private float crouchBrakeDeceleration = 12f;
        [Tooltip("Arrancada de corredor de pista, MIENTRAS suena el clip: qué tan rápido sube el cuerpo desde el paso agachado hasta Crouch Run Start Body Speed (m/s por segundo). Más bajo = el cuerpo se separa más despacio del suelo; más alto = más seco.")]
        [SerializeField, Min(0.1f)] private float crouchRunAcceleration = 2.5f;
        [Tooltip("Arrancada de corredor de pista: velocidad máxima del cuerpo (m/s) mientras suena el clip de la arrancada. Debe parecerse a lo que avanzan las piernas del clip. Al terminar el clip, el cuerpo sube desde aquí hasta correr con Crouch Run Exit Acceleration. Más bajo = sale más lento del clip; más alto = más cerca de la carrera. Se ajusta probando.")]
        [SerializeField, Min(0f)] private float crouchRunStartBodySpeed = 2.5f;
        [Tooltip("Arrancada de corredor de pista, AL TERMINAR el clip: qué tan rápido sube el cuerpo hasta la carrera completa (m/s por segundo). Más bajo = sube más gradual y natural; más alto = más seco. Con 4, de 2.5 a 6.5 m/s tarda más o menos 1 segundo.")]
        [SerializeField, Min(0.1f)] private float crouchRunExitAcceleration = 4f;
        [Tooltip("Agachado: intensidad de correr (0 a 1) que hay que alcanzar para que se levante con la arrancada de corredor de pista. Cada golpe a A suma 0.2, así que con 0.5 hacen falta unos 3 golpes seguidos; un golpe suelto no hace nada y sigue caminando agachado. Más alto = más golpes; más bajo = menos. Con Shift en el teclado la intensidad es 1, así que arranca de inmediato.")]
        [SerializeField, Range(0.05f, 1f)] private float crouchRunStartRunAmount = 0.5f;

        [Header("Frenar corriendo (trote)")]
        [Tooltip("Qué tan fuerte frena el cuerpo de pie al bajar de la velocidad de correr, al soltar la palanca o bajar la intensidad de correr (m/s por segundo). Al soltar la palanca la frenada suave sigue hasta parar del todo. Más bajo = frenada más larga, así el trote alcanza a verse; más alto = más seca. Con 6, de correr a tope hasta caminar tarda más o menos 0.85 segundos, y hasta parar 1.1 segundos. No afecta a las curvas, a agacharse ni a aterrizar.")]
        [SerializeField, Min(1f)] private float runBrakeDeceleration = 6f;
        [Tooltip("Velocidad mínima (m/s) con la que se viene para que, al bajar de velocidad, entre el trote del Animator (parámetro RunDecelerating). Por debajo de esto, al frenar no hay trote. Después de aterrizar de un salto corriendo la velocidad de entrada baja a la del salto en el aire (Running Jump Max Speed menos un margen).")]
        [SerializeField, Min(0f)] private float runDecelEnterSpeed = 4.5f;
        [Tooltip("Velocidad (m/s) por debajo de la cual el trote termina y vuelve la animación de caminar. Un poco más que la velocidad de caminar. Si la palanca está suelta, al terminar el trote empieza el último paso (Run to Stop).")]
        [SerializeField, Min(0f)] private float runDecelExitSpeed = 2f;
        [Tooltip("Último paso al parar corriendo (Run to Stop): segundos que tarda el cuerpo en parar del todo desde que termina el trote con la palanca suelta (el cuerpo frena de forma pareja durante ese tiempo). Debe parecerse a lo que dura el movimiento de las piernas en el clip: más corto = el cuerpo para antes y los últimos pasos patinan en el sitio; más largo = el cuerpo sigue avanzando cuando las piernas ya pararon. Se ajusta probando junto con Run To Stop End Fraction del Player Animation Driver.")]
        [SerializeField, Min(0.1f)] private float runToStopDuration = 0.8f;

        [Header("Arrancar a correr (trote de arranque)")]
        [Tooltip("Velocidad mínima (m/s) a la que, acelerando de caminar hacia correr, entra el trote de arranque del Animator (parámetro RunAccelerating, estado Standard Run). Debe ser un poco más que la de caminar. Con 2.2 entra con dos golpes a A seguidos; más alto = entra más tarde, ya casi corriendo. También marca cuándo, después de aterrizar de un salto corriendo, se considera que se volvió a arrancar de caminar (y el trote de arranque vuelve a poder entrar).")]
        [SerializeField, Min(0f)] private float runAccelEnterSpeed = 2.2f;
        [Tooltip("Velocidad (m/s) a partir de la cual el trote de arranque termina y el Animator vuelve al Blend Tree de pie para correr. Debajo de la de correr (6.5). Más bajo = el trote dura menos; más alto = dura más, pero el Blend Tree ya viene muy cerca de la carrera. Se ajusta probando junto con la mezcla de salida del Animator.")]
        [SerializeField, Min(0f)] private float runAccelExitSpeed = 4.5f;

        [Header("Frenar caminando")]
        [Tooltip("Velocidad mínima (m/s) con la que se viene caminando para que, al soltar la palanca, salga la animación Stop Walking. Por debajo (arrancando o casi quieto) no hay frenado animado.")]
        [SerializeField, Min(0f)] private float stopWalkMinSpeed = 0.9f;
        [Tooltip("Segundos que tarda el cuerpo en parar del todo al soltar la palanca caminando, mientras suena Stop Walking (el cuerpo frena de forma pareja durante ese tiempo). Debe parecerse a lo que dura el movimiento de las piernas en el clip: más corto = el cuerpo para antes y los últimos pasos patinan en el sitio; más largo = el cuerpo sigue avanzando cuando las piernas ya pararon. Se ajusta probando junto con Stop Walking End Fraction del Player Animation Driver.")]
        [SerializeField, Min(0.1f)] private float walkStopDuration = 0.9f;

        [Header("Salto y gravedad")]
        [SerializeField, Min(0f)] private float jumpHeight = 1f;
        [Tooltip("Valor negativo. Más fuerte que la gravedad real (-9.81) para que el salto se sienta ágil.")]
        [SerializeField] private float gravity = -20f;
        [Tooltip("Salto en el sitio (sin empujar la palanca ni W A S D): segundos entre pulsar saltar y que el cuerpo despegue. Es el tiempo de la flexión de rodillas de la animación. 0 = despega al instante.")]
        [SerializeField, Min(0f)] private float takeoffDelay = 0.69f;
        [Tooltip("Salto hacia adelante (con la palanca o W A S D empujados): igual que Takeoff Delay pero para la animación Forward Jump. Se ajusta probando.")]
        [SerializeField, Min(0f)] private float forwardTakeoffDelay = 0.4f;
        [Tooltip("Salto corriendo: igual que Takeoff Delay pero para la animación del salto corriendo. Se ajusta probando.")]
        [SerializeField, Min(0f)] private float runningTakeoffDelay = 0.2f;
        [Tooltip("Segundos después de aterrizar en los que el cuerpo se mantiene quieto (frena con Landing Braking) y no se acepta otro salto. Además, nunca se acepta otro salto mientras la animación de salto siga activa.")]
        [SerializeField, Min(0f)] private float jumpRecovery = 0.1f;

        [Header("Salto: avance horizontal")]
        [Tooltip("Velocidad máxima horizontal en el aire (m/s). Salto parado: avanza más o menos un paso. Corriendo: llega un poco más lejos, sin exagerar.")]
        [SerializeField, Min(0f)] private float jumpMaxSpeed = 3f;
        [Tooltip("Velocidad máxima horizontal en el aire para el salto corriendo (m/s). Un poco más que Jump Max Speed, para que llegue más lejos sin exagerar. Si se suelta la palanca en el aire, el cuerpo conserva esta velocidad hasta aterrizar.")]
        [SerializeField, Min(0f)] private float runningJumpMaxSpeed = 4.5f;
        [Tooltip("Qué tan rápido se detiene el cuerpo durante la flexión previa al despegue (m/s por segundo). Más alto = se detiene antes y patina menos.")]
        [SerializeField, Min(0f)] private float takeoffBraking = 15f;
        [Tooltip("Qué tan rápido se detiene el cuerpo al aterrizar, para no deslizarse con la velocidad que traía del aire (m/s por segundo). Más alto = frena más de golpe.")]
        [SerializeField, Min(0f)] private float landingBraking = 200f;
        [Tooltip("Después de aterrizar, el cuerpo vuelve a poder moverse cuando la animación de salto lleva esta parte de su recorrido (0 a 1). 0.7 = recupera el control cuando falta el 30 %. Más bajo = recupera el control antes, pero puede patinar.")]
        [SerializeField, Range(0.3f, 1f)] private float landingReleaseFraction = 0.7f;

        private CharacterController controller;
        private PlayerAnimationDriver animationDriver;
        private Vector3 horizontalVelocity;
        private float verticalVelocity;
        private bool takeoffPending;
        private float takeoffTimer;
        private bool airborneFromJump;
        private float airborneTime;
        private float recoveryTimer;
        private JumpKind currentJumpKind;
        private bool turningAround;
        private float turnElapsed;
        private float turnStartYaw;
        private float turnYawDelta;
        private float turnCooldownTimer;
        private float curveTurnSign;
        private bool crouching;
        private bool crouchBraking;
        private bool risingFromCrouch;
        private float lastRunAmount;
        private bool crouchRunArmed;
        private bool runDecelerating;
        private bool runAccelerating;
        private float runAccelHold;
        private bool speedingUpToRunNow;
        private bool postRunJump;
        private bool brakingFromRun;
        private bool stoppingWalk;
        private float stopWalkDeceleration;
        private bool stoppingRun;
        private float stopRunDeceleration;
        private bool hadMoveInput;
        private float runDecelHold;
        private float previousGroundSpeed;
        private float smoothedDropRate;
        private float standingHeight;
        private Vector3 standingCenter;

        /// <summary>
        /// Se dispara en el cuadro en que el personaje empieza un salto (para animaciones y sonidos).
        /// El valor dice de qué tipo es: en el sitio, hacia adelante o corriendo.
        /// </summary>
        public event System.Action<JumpKind> Jumped;

        /// <summary>
        /// Se dispara en el cuadro en que el cuerpo aterriza de un salto (para la vibración del control
        /// y sonidos). El valor es el tipo del salto que terminó.
        /// </summary>
        public event System.Action<JumpKind> Landed;

        /// <summary>
        /// Se dispara en el cuadro en que el personaje empieza a dar la vuelta corriendo.
        /// El valor es verdadero si debe usarse el clip espejo (según hacia qué lado gira el cuerpo).
        /// </summary>
        public event System.Action<bool> TurnedAround;

        /// <summary>Se dispara cuando el personaje se agacha (verdadero) o se levanta (falso).</summary>
        public event System.Action<bool> CrouchChanged;

        /// <summary>
        /// Se dispara en el cuadro en que el personaje se levanta del agachado porque se pidió correr
        /// (para la arrancada tipo corredor de pista). Se dispara justo después de CrouchChanged(falso).
        /// </summary>
        public event System.Action CrouchRunStarted;

        /// <summary>
        /// Se dispara en el cuadro en que se suelta la palanca caminando (de pie, en el piso, sin venir de
        /// correr): para la animación Stop Walking. El cuerpo frena durante walkStopDuration segundos.
        /// </summary>
        public event System.Action StoppedWalking;

        /// <summary>
        /// Se dispara en el cuadro en que termina el trote con la palanca suelta (se venía corriendo y bajando
        /// de velocidad): para la animación Run to Stop, el último paso al parar corriendo. El cuerpo frena
        /// durante runToStopDuration segundos.
        /// </summary>
        public event System.Action StoppedRunning;

        /// <summary>Verdadero mientras el personaje está agachado.</summary>
        public bool IsCrouching
        {
            get { return crouching; }
        }

        /// <summary>
        /// Verdadero mientras el personaje, de pie y en el piso, viene corriendo y su velocidad baja de forma
        /// sostenida (suelta la palanca o baja la intensidad de correr). Sirve para el trote al frenar.
        /// </summary>
        public bool IsRunDecelerating
        {
            get { return runDecelerating; }
        }

        /// <summary>
        /// Verdadero mientras el personaje, de pie y en el piso, acelera de caminar hacia correr en línea recta
        /// (entre runAccelEnterSpeed y runAccelExitSpeed). Sirve para el trote de arranque.
        /// </summary>
        public bool IsRunAccelerating
        {
            get { return runAccelerating; }
        }

        /// <summary>Permite asignar la cámara desde código (por ejemplo, desde el constructor de escenas).</summary>
        public void SetCamera(Transform newCamera)
        {
            cameraTransform = newCamera;
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            animationDriver = GetComponent<PlayerAnimationDriver>();
            standingHeight = controller.height;
            standingCenter = controller.center;

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            // La vibración al aterrizar se agrega sola, así no hay que tocar la escena.
            if (GetComponent<LandingRumble>() == null)
            {
                gameObject.AddComponent<LandingRumble>();
            }
        }

        private void Update()
        {
            // Se lee al inicio de todos los cuadros (aunque esté dando la vuelta) para no perder golpes al botón A.
            float runAmount = GameInput.RunAmount;

            bool grounded = controller.isGrounded;
            if (grounded && verticalVelocity < 0f)
            {
                verticalVelocity = GroundedStickVelocity;
            }

            UpdateCrouch(grounded, runAmount);
            UpdateJump(grounded);

            Vector3 desiredDirection = GetDesiredDirection();

            // Cuadro en que se suelta la palanca (se movía en el cuadro anterior y ahora no).
            bool hasMoveInput = desiredDirection.sqrMagnitude > MinInputSqrMagnitude;
            bool stickReleased = hadMoveInput && !hasMoveInput;
            hadMoveInput = hasMoveInput;

            if (!grounded)
            {
                stoppingWalk = false;
                stoppingRun = false;
            }

            if (turnCooldownTimer > 0f)
            {
                turnCooldownTimer -= Time.deltaTime;
            }

            if (!turningAround && CanStartTurnAround(grounded, desiredDirection))
            {
                StartTurnAround(desiredDirection);
            }

            if (turningAround)
            {
                curveTurnSign = 0f;
                runDecelerating = false;
                runDecelHold = 0f;
                runAccelerating = false;
                runAccelHold = 0f;
                smoothedDropRate = 0f;
                previousGroundSpeed = horizontalVelocity.magnitude;
                UpdateTurnAround(grounded, desiredDirection);
                return;
            }

            // Entre caminar (0) y correr (1): golpeando A la intensidad sube poco a poco.
            // Agachado no se corre: la velocidad es la de caminar agachado.
            float targetSpeed = crouching ? crouchSpeed : Mathf.Lerp(walkSpeed, runSpeed, runAmount);
            float currentAcceleration = acceleration;
            bool runningJump = currentJumpKind == JumpKind.Running;

            // Verdadero cuando el personaje se mueve "normal" por el piso (sin salto de por medio).
            // Solo en ese caso se aplican las curvas y el arranque gradual.
            bool freeMovement = false;

            // Verdadero en un salto corriendo (flexión previa o aire) cuando no hay palanca: el cuerpo no
            // frena, conserva su velocidad (topada en runningJumpMaxSpeed) para aterrizar todavía corriendo.
            bool keepAirSpeed = false;

            // Mientras las piernas están quietas el cuerpo tampoco avanza: si no, patina.
            // Eso pasa en la flexión previa al despegue, y al aterrizar: siempre durante el
            // respiro (recoveryTimer), y después hasta que la animación de salto llegue a
            // landingReleaseFraction. Al aterrizar se frena más fuerte, porque el cuerpo trae
            // la velocidad que tenía en el aire. El salto corriendo es la excepción: la
            // animación va en plena carrera, así que el cuerpo no se frena ni antes ni después.
            if (crouchBraking)
            {
                // Se pidió agacharse corriendo: frena poco a poco en línea recta; al bajar de
                // crouchStartMaxSpeed se agacha (UpdateCrouch).
                targetSpeed = 0f;
                currentAcceleration = crouchBrakeDeceleration;
            }
            else if (takeoffPending)
            {
                if (runningJump)
                {
                    targetSpeed = Mathf.Min(targetSpeed, runningJumpMaxSpeed);
                    keepAirSpeed = !hasMoveInput;
                }
                else
                {
                    targetSpeed = 0f;
                    currentAcceleration = takeoffBraking;
                }
            }
            else if (grounded && !airborneFromJump && !runningJump
                && (recoveryTimer > 0f || HoldsBodyAfterLanding()))
            {
                targetSpeed = 0f;
                currentAcceleration = landingBraking;
            }
            else if (airborneFromJump)
            {
                // En el aire no se puede ir más rápido que el límite del tipo de salto.
                targetSpeed = Mathf.Min(targetSpeed, runningJump ? runningJumpMaxSpeed : jumpMaxSpeed);
                keepAirSpeed = runningJump && !hasMoveInput;
            }
            else
            {
                freeMovement = grounded;
                if (freeMovement)
                {
                    // Después de aterrizar de un salto corriendo, la marca termina cuando la velocidad baja
                    // hasta la de arrancar de caminar (se volvió a empezar) o sube hasta la de la carrera.
                    if (postRunJump)
                    {
                        float landedSpeed = horizontalVelocity.magnitude;
                        if (landedSpeed <= runAccelEnterSpeed || landedSpeed >= runAccelExitSpeed)
                        {
                            postRunJump = false;
                        }
                    }

                    if (stickReleased)
                    {
                        TryStartStopWalk();
                    }

                    currentAcceleration = GetGroundAcceleration(
                        targetSpeed, desiredDirection.sqrMagnitude > MinInputSqrMagnitude);

                    // Mientras suena la arrancada de corredor de pista el cuerpo va más lento, a la
                    // velocidad de las piernas del clip; al terminar el clip sube hasta la carrera.
                    if (risingFromCrouch && IsCrouchRunStartClipActive())
                    {
                        targetSpeed = Mathf.Min(targetSpeed, crouchRunStartBodySpeed);
                    }
                }
            }

            // Curva: la dirección de avance gira de forma gradual (caminando o corriendo), en vez de que
            // la velocidad cambie en línea recta, que se ve como un giro resbalando.
            bool arcing = freeMovement
                && desiredDirection.sqrMagnitude > MinInputSqrMagnitude
                && horizontalVelocity.magnitude > CurveMinSpeed;

            if (arcing)
            {
                SteerCurve(desiredDirection, targetSpeed, currentAcceleration);
            }
            else
            {
                curveTurnSign = 0f;
                if (keepAirSpeed)
                {
                    // Palanca suelta en un salto corriendo: sin frenar, solo se limita a la velocidad del salto.
                    horizontalVelocity = Vector3.ClampMagnitude(horizontalVelocity, runningJumpMaxSpeed);
                }
                else
                {
                    Vector3 targetVelocity = desiredDirection * targetSpeed;
                    horizontalVelocity = Vector3.MoveTowards(
                        horizontalVelocity, targetVelocity, currentAcceleration * Time.deltaTime);
                }
            }

            verticalVelocity += gravity * Time.deltaTime;

            Vector3 velocity = horizontalVelocity + Vector3.up * verticalVelocity;
            controller.Move(velocity * Time.deltaTime);

            UpdateRunDeceleration(freeMovement, desiredDirection);
            UpdateRunAcceleration(
                freeMovement && !crouching && !risingFromCrouch && !postRunJump && speedingUpToRunNow,
                desiredDirection);

            // En curva (o frenando para agacharse) el cuerpo mira hacia donde va de verdad, no hacia
            // donde apunta la palanca. Agachado el cuerpo gira al menos tan rápido como la curva, para
            // que no se quede atrás de la dirección de avance.
            float bodyTurnSpeed = crouching
                ? Mathf.Max(turnSpeedDegrees, crouchCurveTurnDegrees)
                : turnSpeedDegrees;
            TurnTowards(arcing || crouchBraking ? horizontalVelocity : desiredDirection, bodyTurnSpeed);
        }

        /// <summary>
        /// Se llama en el cuadro en que se suelta la palanca. Si se venía caminando (de pie, en el piso,
        /// a una velocidad entre stopWalkMinSpeed y la de caminar más un margen, sin trote ni frenada desde
        /// correr ni arrancada desde agachado) empieza el frenado animado: dispara StoppedWalking y el
        /// cuerpo frena de forma pareja durante walkStopDuration segundos (desaceleración = velocidad /
        /// duración) hasta parar.
        /// </summary>
        private void TryStartStopWalk()
        {
            if (crouching || crouchBraking || risingFromCrouch || brakingFromRun || runDecelerating || stoppingRun)
            {
                return;
            }

            float speed = horizontalVelocity.magnitude;
            if (speed < stopWalkMinSpeed || speed > walkSpeed + StopWalkSpeedMargin)
            {
                return;
            }

            stoppingWalk = true;
            stopWalkDeceleration = speed / Mathf.Max(walkStopDuration, 0.1f);
            StoppedWalking?.Invoke();
        }

        /// <summary>
        /// Empieza el último paso al parar corriendo: dispara StoppedRunning y el cuerpo frena de forma
        /// pareja durante runToStopDuration segundos (desaceleración = velocidad / duración) hasta parar.
        /// </summary>
        private void StartRunToStop(float speed)
        {
            stoppingRun = true;
            stoppingWalk = false;
            stopRunDeceleration = speed / Mathf.Max(runToStopDuration, 0.1f);
            StoppedRunning?.Invoke();
        }

        /// <summary>
        /// Detecta cuándo el personaje, de pie y en el piso, viene corriendo y baja de velocidad (suelta la
        /// palanca o baja la intensidad de correr): runDecelerating. Entra cuando se venía al menos a
        /// runDecelEnterSpeed y la caída de velocidad suavizada pasa de RunDecelEnterRate durante
        /// RunDecelEnterDelay segundos seguidos; sale cuando la velocidad baja de runDecelExitSpeed o la
        /// caída baja de RunDecelStayRate. Después de aterrizar de un salto corriendo (postRunJump) la
        /// velocidad de entrada baja a la del salto en el aire (runningJumpMaxSpeed menos un margen) y la espera
        /// se acorta, porque el cuerpo ya no vuelve a la velocidad de carrera y baja con la frenada suave. No
        /// cuenta durante curvas cerradas, agacharse, la arrancada desde agachado, saltos ni el giro de 180.
        /// Si el trote termina porque la velocidad bajó de runDecelExitSpeed con la palanca suelta, empieza el
        /// último paso (Run to Stop).
        /// </summary>
        private void UpdateRunDeceleration(bool freeMovement, Vector3 desiredDirection)
        {
            float speed = horizontalVelocity.magnitude;
            float deltaTime = Time.deltaTime;
            float dropRate = deltaTime > 0f ? (previousGroundSpeed - speed) / deltaTime : 0f;
            previousGroundSpeed = speed;
            bool wasRunDecelerating = runDecelerating;

            bool straight = desiredDirection.sqrMagnitude < MinInputSqrMagnitude
                || Vector3.Angle(horizontalVelocity, desiredDirection) < RunDecelMaxAngle;
            bool allowed = freeMovement && !crouching && !crouchBraking && !risingFromCrouch && straight;

            if (!allowed || speed <= runDecelExitSpeed)
            {
                runDecelerating = false;
                runDecelHold = 0f;
                smoothedDropRate = 0f;

                // El trote terminó por velocidad con la palanca suelta: último paso hasta parar.
                if (wasRunDecelerating && allowed && brakingFromRun && !stoppingRun
                    && desiredDirection.sqrMagnitude < MinInputSqrMagnitude && speed > SpeedEpsilon)
                {
                    StartRunToStop(speed);
                }

                return;
            }

            float enterSpeed = postRunJump
                ? Mathf.Min(runDecelEnterSpeed, runningJumpMaxSpeed - PostJumpDecelEnterMargin)
                : runDecelEnterSpeed;
            float enterDelay = postRunJump ? PostJumpDecelEnterDelay : RunDecelEnterDelay;

            float blend = 1f - Mathf.Exp(-deltaTime / RunDecelSmoothTime);
            smoothedDropRate = Mathf.Lerp(smoothedDropRate, dropRate, blend);

            if (runDecelerating)
            {
                if (smoothedDropRate < RunDecelStayRate)
                {
                    runDecelerating = false;
                    runDecelHold = 0f;
                }
            }
            else if (speed >= enterSpeed && smoothedDropRate > RunDecelEnterRate)
            {
                runDecelHold += deltaTime;
                if (runDecelHold >= enterDelay)
                {
                    runDecelerating = true;
                }
            }
            else
            {
                runDecelHold = 0f;
            }
        }

        /// <summary>
        /// Trote de arranque: runAccelerating vale verdadero mientras el personaje, de pie, en el piso y en
        /// línea recta, acelera de caminar hacia correr (allowed viene de GetGroundAcceleration), desde que
        /// lleva RunAccelEnterDelay segundos seguidos por encima de runAccelEnterSpeed hasta que llega a
        /// runAccelExitSpeed. Se corta al dejar de pedir correr, soltar la palanca, un giro cerrado, un salto,
        /// agacharse o la arrancada desde agachado (que ya tiene su propio clip). Tampoco entra después de
        /// aterrizar de un salto corriendo (postRunJump): ahí no se arranca de caminar, se sigue corriendo.
        /// </summary>
        private void UpdateRunAcceleration(bool allowed, Vector3 desiredDirection)
        {
            float speed = horizontalVelocity.magnitude;
            bool straight = desiredDirection.sqrMagnitude > MinInputSqrMagnitude
                && Vector3.Angle(horizontalVelocity, desiredDirection) < RunAccelMaxAngle;

            if (!allowed || !straight || speed >= runAccelExitSpeed)
            {
                runAccelerating = false;
                runAccelHold = 0f;
                return;
            }

            if (runAccelerating)
            {
                return;
            }

            if (speed >= runAccelEnterSpeed)
            {
                runAccelHold += Time.deltaTime;
                if (runAccelHold >= RunAccelEnterDelay)
                {
                    runAccelerating = true;
                }
            }
            else
            {
                runAccelHold = 0f;
            }
        }

        /// <summary>
        /// Agacharse: un toque agacha y otro levanta. Si se pide agacharse yendo rápido, primero frena
        /// (crouchBraking) y al bajar de crouchStartMaxSpeed se agacha. No se agacha en el aire, ni durante
        /// un salto, el giro de 180 o la arrancada tipo corredor de pista. Si el cuerpo de colisión se
        /// achica (shrinkColliderWhenCrouching), para levantarse tiene que haber espacio libre encima.
        /// Agachado, si se empuja la palanca y la intensidad de correr llega a crouchRunStartRunAmount con
        /// una petición NUEVA (la intensidad sube, o ya se había soltado del todo), el personaje se levanta
        /// solo (CrouchRunStarted dispara la arrancada) y sube hacia la carrera (risingFromCrouch): durante
        /// el clip hasta crouchRunStartBodySpeed con crouchRunAcceleration, y después hasta correr con
        /// crouchRunExitAcceleration. Un golpe suelto a A no llega al umbral y no hace nada. La intensidad
        /// que queda de haber corrido justo antes de agacharse no cuenta como petición.
        /// </summary>
        private void UpdateCrouch(bool grounded, float runAmount)
        {
            bool busy = !grounded || takeoffPending || airborneFromJump || turningAround
                || (animationDriver != null && animationDriver.CrouchRunStartActive);

            // Petición nueva de correr estando agachado: la intensidad sube, o ya estaba en cero.
            bool runRising = runAmount > lastRunAmount + RunRisingEpsilon;
            lastRunAmount = runAmount;
            if (!crouching)
            {
                crouchRunArmed = false;
            }
            else if (runAmount <= 0f || runRising)
            {
                crouchRunArmed = true;
            }

            if (crouchBraking)
            {
                if (busy)
                {
                    crouchBraking = false;
                }
                else if (horizontalVelocity.magnitude <= crouchStartMaxSpeed)
                {
                    crouchBraking = false;
                    SetCrouching(true);
                }
            }

            // Agachado y pidiendo correr con suficiente intensidad: se levanta (si hay espacio) y acelera
            // hacia la carrera.
            if (crouching && crouchRunArmed && runAmount >= crouchRunStartRunAmount
                && GameInput.Move.sqrMagnitude > MinInputSqrMagnitude && CanStandUp())
            {
                SetCrouching(false);
                risingFromCrouch = true;
                CrouchRunStarted?.Invoke();
                return;
            }

            if (!GameInput.CrouchPressed)
            {
                return;
            }

            if (crouching)
            {
                if (CanStandUp())
                {
                    SetCrouching(false);
                }

                return;
            }

            if (crouchBraking)
            {
                // Otro toque mientras frena: se cancela y sigue corriendo.
                crouchBraking = false;
                return;
            }

            if (busy || recoveryTimer > 0f || IsJumpAnimationBusy())
            {
                return;
            }

            if (horizontalVelocity.magnitude > crouchStartMaxSpeed)
            {
                crouchBraking = true;
            }
            else
            {
                SetCrouching(true);
            }
        }

        private void SetCrouching(bool value)
        {
            if (crouching == value)
            {
                return;
            }

            crouching = value;
            risingFromCrouch = false;
            brakingFromRun = false;
            stoppingWalk = false;
            stoppingRun = false;
            postRunJump = false;

            if (shrinkColliderWhenCrouching)
            {
                // El cuerpo se achica manteniendo los pies en el mismo sitio.
                float newHeight = value ? standingHeight * crouchHeightFraction : standingHeight;
                controller.height = newHeight;
                controller.center = new Vector3(
                    standingCenter.x,
                    standingCenter.y - standingHeight * 0.5f + newHeight * 0.5f,
                    standingCenter.z);
            }

            CrouchChanged?.Invoke(value);
        }

        /// <summary>
        /// Verdadero si hay espacio para ponerse de pie. Si el cuerpo de colisión no se achica, siempre
        /// es verdadero. Si se achica: un rayo hacia arriba desde el centro del cuerpo agachado, hasta
        /// donde llegaría la cabeza de pie. El propio collider no cuenta porque el rayo empieza dentro de él.
        /// </summary>
        private bool CanStandUp()
        {
            if (!shrinkColliderWhenCrouching)
            {
                return true;
            }

            Vector3 origin = transform.position + controller.center;
            float standingTop = standingCenter.y + standingHeight * 0.5f;
            float distance = standingTop - controller.center.y + StandUpClearance;
            return !Physics.Raycast(origin, Vector3.up, distance, Physics.AllLayers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Verdadero mientras la arrancada de corredor de pista está pedida o sonando en el Animator.</summary>
        private bool IsCrouchRunStartClipActive()
        {
            return animationDriver != null && animationDriver.CrouchRunStartActive;
        }

        /// <summary>
        /// Aceleración en el piso. Agachado, el cuerpo arranca y frena con crouchAcceleration (fluido).
        /// De pie, la subida hacia correr es gradual: el personaje arranca caminando y luego acelera
        /// con runAcceleration (y mientras acelera así, speedingUpToRunNow vale verdadero, para el trote de
        /// arranque). Justo después de levantarse del agachado para correr: con
        /// crouchRunAcceleration mientras suena el clip de la arrancada y con crouchRunExitAcceleration
        /// después. Bajar de la velocidad de correr hacia la de caminar también es gradual, con
        /// runBrakeDeceleration (así alcanza a verse el trote). Al soltar la palanca viniendo de correr esa
        /// frenada suave empieza de inmediato (aunque la velocidad deseada por la intensidad de correr siga
        /// alta, porque GameInput la mantiene un momento) y sigue hasta parar del todo (brakingFromRun), en
        /// vez de caer de golpe desde el paso de caminar. Cuando el trote termina con la palanca suelta
        /// (stoppingRun), el cuerpo frena de forma pareja durante runToStopDuration segundos hasta parar,
        /// mientras suena Run to Stop. Al soltar la palanca caminando (stoppingWalk) el cuerpo frena de forma
        /// pareja durante walkStopDuration segundos hasta parar, mientras suena Stop Walking. Para el resto
        /// (arrancar de quieto hasta el paso de caminar, frenar desde el paso de caminar sin frenado
        /// animado) se usa la aceleración normal, que es más seca.
        /// </summary>
        private float GetGroundAcceleration(float targetSpeed, bool hasInput)
        {
            speedingUpToRunNow = false;

            if (crouching)
            {
                return crouchAcceleration;
            }

            float speed = horizontalVelocity.magnitude;

            // El último paso al parar corriendo termina al parar o al volver a empujar la palanca.
            if (stoppingRun && (hasInput || speed <= SpeedEpsilon))
            {
                stoppingRun = false;
            }

            // El frenado caminando termina al parar o al volver a empujar la palanca.
            if (stoppingWalk && (hasInput || speed <= SpeedEpsilon))
            {
                stoppingWalk = false;
            }

            // La frenada que viene de correr termina al parar o al volver a empujar la palanca.
            if (brakingFromRun && (hasInput || speed <= SpeedEpsilon))
            {
                brakingFromRun = false;
            }

            // El arranque desde el agachado termina al llegar a la velocidad deseada, al soltar la
            // palanca o al dejar de pedir correr.
            if (risingFromCrouch
                && (!hasInput || targetSpeed <= walkSpeed + SpeedEpsilon || speed >= targetSpeed - SpeedEpsilon))
            {
                risingFromCrouch = false;
            }

            if (stoppingRun)
            {
                return stopRunDeceleration;
            }

            if (stoppingWalk)
            {
                return stopWalkDeceleration;
            }

            float gradualFromSpeed = Mathf.Min(walkSpeed, crouchSpeed);
            bool speedingUpToRun = hasInput
                && targetSpeed > walkSpeed + SpeedEpsilon
                && speed >= gradualFromSpeed - SpeedEpsilon
                && speed < targetSpeed;
            speedingUpToRunNow = speedingUpToRun;

            if (!speedingUpToRun)
            {
                // Bajando desde la carrera: frenada gradual. Sin palanca el cuerpo va a parar de todos
                // modos, así que cuenta aunque la velocidad deseada por la intensidad de correr siga alta.
                bool slowingFromRun = speed > walkSpeed + SpeedEpsilon
                    && (targetSpeed < speed - SpeedEpsilon || !hasInput);
                if (slowingFromRun)
                {
                    if (!hasInput)
                    {
                        brakingFromRun = true;
                    }

                    return runBrakeDeceleration;
                }

                // Palanca suelta viniendo de correr: la frenada suave sigue hasta parar.
                if (brakingFromRun)
                {
                    return runBrakeDeceleration;
                }

                return acceleration;
            }

            if (!risingFromCrouch)
            {
                return runAcceleration;
            }

            return IsCrouchRunStartClipActive() ? crouchRunAcceleration : crouchRunExitAcceleration;
        }

        /// <summary>
        /// Gira la velocidad hacia la dirección deseada con un límite de grados por segundo (el de
        /// caminar o el de correr, mezclados según la velocidad; agachado, crouchCurveTurnDegrees) y ajusta
        /// la rapidez por separado.
        /// Caminando la rapidez no baja: da una curva cerrada con unos pasos. Corriendo, en un giro
        /// cerrado la rapidez deseada baja, así que el personaje frena, gira y vuelve a acelerar.
        /// Si la palanca apunta casi al lado contrario, el sentido de giro se fija (curveTurnSign) para
        /// que no cambie de un cuadro a otro.
        /// </summary>
        private void SteerCurve(Vector3 desiredDirection, float targetSpeed, float currentAcceleration)
        {
            float speed = horizontalVelocity.magnitude;
            float speedT = Mathf.InverseLerp(walkSpeed, runSpeed, speed);
            float turnRate = crouching
                ? crouchCurveTurnDegrees
                : Mathf.Lerp(walkCurveTurnDegrees, runTurnSpeedDegrees, speedT);

            float signedAngle = Vector3.SignedAngle(horizontalVelocity, desiredDirection, Vector3.up);
            float absAngle = Mathf.Abs(signedAngle);

            if (absAngle >= CurveTurnLockAngle)
            {
                if (curveTurnSign == 0f)
                {
                    curveTurnSign = signedAngle >= 0f ? 1f : -1f;
                }

                signedAngle = curveTurnSign * absAngle;
            }
            else if (absAngle < CurveTurnReleaseAngle)
            {
                curveTurnSign = 0f;
            }

            float maxStep = turnRate * Time.deltaTime;
            float step = Mathf.Clamp(signedAngle, -maxStep, maxStep);
            horizontalVelocity = Quaternion.AngleAxis(step, Vector3.up) * horizontalVelocity;

            float remainingAngle = Vector3.Angle(horizontalVelocity, desiredDirection);
            float curveSpeed = targetSpeed * Mathf.Clamp01(desiredDirection.magnitude);
            if (targetSpeed > walkSpeed + SpeedEpsilon)
            {
                float sharpness = Mathf.InverseLerp(CurveBrakeStartAngle, sharpTurnAngle, remainingAngle);
                curveSpeed *= Mathf.Lerp(1f, sharpTurnSpeedFactor, sharpness);
            }

            // Frenar en un giro real es rápido; volver a acelerar al salir de la curva usa la aceleración
            // recibida. Si la dirección ya está casi alineada (bajar de velocidad en línea recta), se respeta
            // la aceleración recibida, para que la frenada gradual de correr a caminar no se salte.
            bool realTurn = remainingAngle >= CurveBrakeStartAngle || crouching;
            float rate = curveSpeed < speed && realTurn
                ? Mathf.Max(currentAcceleration, acceleration)
                : currentAcceleration;
            float newSpeed = Mathf.MoveTowards(speed, curveSpeed, rate * Time.deltaTime);
            horizontalVelocity = horizontalVelocity.normalized * newSpeed;
        }

        /// <summary>
        /// Cuándo se da la vuelta con la animación: en el piso, corriendo rápido, sin salto de por medio,
        /// sin agacharse, y la palanca apunta casi al lado contrario de hacia dónde se corre.
        /// </summary>
        private bool CanStartTurnAround(bool grounded, Vector3 desiredDirection)
        {
            if (!grounded || takeoffPending || airborneFromJump || recoveryTimer > 0f || turnCooldownTimer > 0f)
            {
                return false;
            }

            if (crouching || crouchBraking)
            {
                return false;
            }

            if (desiredDirection.sqrMagnitude < MinInputSqrMagnitude
                || horizontalVelocity.magnitude < turnAroundMinSpeed)
            {
                return false;
            }

            if (IsJumpAnimationBusy())
            {
                return false;
            }

            return Vector3.Angle(horizontalVelocity, desiredDirection) >= turnAroundAngle;
        }

        private void StartTurnAround(Vector3 desiredDirection)
        {
            turningAround = true;
            risingFromCrouch = false;
            brakingFromRun = false;
            stoppingWalk = false;
            stoppingRun = false;
            postRunJump = false;
            turnElapsed = 0f;
            turnStartYaw = transform.eulerAngles.y;
            float targetYaw = Quaternion.LookRotation(desiredDirection, Vector3.up).eulerAngles.y;
            turnYawDelta = Mathf.DeltaAngle(turnStartYaw, targetYaw);

            // Giro positivo = hacia la derecha. El clip original y el espejo giran cada uno hacia un
            // lado; swapTurnClips intercambia cuál va a cada lado si queda al revés.
            bool mirrored = (turnYawDelta > 0f) != swapTurnClips;
            TurnedAround?.Invoke(mirrored);
        }

        /// <summary>
        /// Durante el giro de 180 el cuerpo gira hacia la dirección que se empujó al empezar, con un reloj
        /// propio que arranca en el instante del trigger (turnRotationDelay y turnRotationDuration). No se
        /// usa el avance del clip porque vale 0 mientras el Animator mezcla la entrada y luego salta.
        /// A la vez frena hasta paso de caminar y avanza hacia donde mira, así los pasos caminando
        /// ocurren durante la vuelta y al terminar ya va caminando hacia el otro lado; desde ahí el
        /// movimiento normal lo acelera poco a poco hasta correr (runAcceleration).
        /// El giro termina cuando el Animator sale del estado Running Turn 180 (original o espejo).
        /// Si el Animator no tiene ese estado, se usa un tiempo fijo (Turn Around Duration).
        /// </summary>
        private void UpdateTurnAround(bool grounded, Vector3 desiredDirection)
        {
            turnElapsed += Time.deltaTime;

            bool finished;
            if (animationDriver != null && animationDriver.HasTurnState)
            {
                finished = turnElapsed > TurnEntryGrace && !animationDriver.TurnAnimationActive;
            }
            else
            {
                finished = turnElapsed >= turnAroundDuration;
            }

            float rotationT = Mathf.SmoothStep(
                0f, 1f, Mathf.InverseLerp(turnRotationDelay, turnRotationDelay + turnRotationDuration, turnElapsed));
            transform.rotation = Quaternion.Euler(0f, turnStartYaw + turnYawDelta * rotationT, 0f);

            // Si se suelta la palanca durante el giro, se frena del todo; si no, camina hacia donde mira.
            Vector3 targetVelocity = Vector3.zero;
            if (desiredDirection.sqrMagnitude > MinInputSqrMagnitude)
            {
                Vector3 facing = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                targetVelocity = facing * walkSpeed;
            }

            horizontalVelocity = Vector3.MoveTowards(
                horizontalVelocity, targetVelocity, turnAroundBraking * Time.deltaTime);

            verticalVelocity += gravity * Time.deltaTime;
            controller.Move((horizontalVelocity + Vector3.up * verticalVelocity) * Time.deltaTime);

            if (finished || !grounded || turnElapsed > TurnMaxDuration)
            {
                turningAround = false;
                turnCooldownTimer = turnAroundCooldown;
            }
        }

        /// <summary>
        /// El salto tiene dos tiempos: al pulsar se avisa a la animación (Jumped) y,
        /// pasado el retraso de despegue, el cuerpo recibe el impulso. Así el personaje flexiona
        /// las rodillas antes de despegar, como en la vida real. El retraso depende del tipo de
        /// salto: en el sitio (takeoffDelay), hacia adelante (forwardTakeoffDelay) o corriendo
        /// (runningTakeoffDelay).
        /// Un salto nuevo solo se acepta cuando el anterior terminó por completo: el cuerpo ya
        /// aterrizó, pasó el respiro y la animación de salto ya no está activa. Si se aceptara
        /// antes, el trigger del Animator quedaría esperando y el desfase se acumularía.
        /// Tampoco se acepta mientras dura el giro de 180, ni agachado (hay que levantarse antes).
        /// Al aterrizar se dispara Landed. Si el salto era corriendo, se marca postRunJump (ver
        /// UpdateRunAcceleration y UpdateRunDeceleration).
        /// </summary>
        private void UpdateJump(bool grounded)
        {
            if (recoveryTimer > 0f)
            {
                recoveryTimer -= Time.deltaTime;
            }

            if (airborneFromJump)
            {
                airborneTime += Time.deltaTime;
                if (grounded && airborneTime > MinAirTimeBeforeLanding)
                {
                    airborneFromJump = false;
                    recoveryTimer = jumpRecovery;
                    postRunJump = currentJumpKind == JumpKind.Running;
                    Landed?.Invoke(currentJumpKind);
                }

                return;
            }

            if (!takeoffPending)
            {
                if (grounded && recoveryTimer <= 0f && !turningAround && !crouching && !crouchBraking
                    && !IsJumpAnimationBusy() && GameInput.JumpPressed)
                {
                    bool moving = GameInput.Move.sqrMagnitude > MinInputSqrMagnitude;
                    JumpKind kind = !moving
                        ? JumpKind.InPlace
                        : (GameInput.Run ? JumpKind.Running : JumpKind.Forward);

                    float delay;
                    switch (kind)
                    {
                        case JumpKind.Running:
                            delay = runningTakeoffDelay;
                            break;
                        case JumpKind.Forward:
                            delay = forwardTakeoffDelay;
                            break;
                        default:
                            delay = takeoffDelay;
                            break;
                    }

                    currentJumpKind = kind;
                    risingFromCrouch = false;
                    brakingFromRun = false;
                    stoppingWalk = false;
                    stoppingRun = false;
                    postRunJump = false;
                    Jumped?.Invoke(kind);

                    if (delay <= 0f)
                    {
                        Launch();
                    }
                    else
                    {
                        takeoffPending = true;
                        takeoffTimer = delay;
                    }
                }

                return;
            }

            if (!grounded)
            {
                // Se cayó o lo sacaron del piso durante la flexión: se cancela el despegue.
                takeoffPending = false;
                return;
            }

            takeoffTimer -= Time.deltaTime;
            if (takeoffTimer <= 0f)
            {
                takeoffPending = false;
                Launch();
            }
        }

        private bool IsJumpAnimationBusy()
        {
            return animationDriver != null && animationDriver.JumpAnimationBusy;
        }

        private bool HoldsBodyAfterLanding()
        {
            return animationDriver != null && animationDriver.JumpAnimationHoldsBody(landingReleaseFraction);
        }

        private void Launch()
        {
            verticalVelocity = Mathf.Sqrt(2f * jumpHeight * Mathf.Abs(gravity));
            airborneFromJump = true;
            airborneTime = 0f;
        }

        /// <summary>Dirección horizontal deseada, relativa a la cámara, con magnitud entre 0 y 1.</summary>
        private Vector3 GetDesiredDirection()
        {
            Vector2 input = GameInput.Move;
            if (input.sqrMagnitude < MinInputSqrMagnitude)
            {
                return Vector3.zero;
            }

            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;

            if (cameraTransform != null)
            {
                forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
                right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
            }

            return forward * input.y + right * input.x;
        }

        private void TurnTowards(Vector3 direction, float degreesPerSecond)
        {
            if (direction.sqrMagnitude < MinInputSqrMagnitude)
            {
                return;
            }

            Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, targetRotation, degreesPerSecond * Time.deltaTime);
        }
    }
}
