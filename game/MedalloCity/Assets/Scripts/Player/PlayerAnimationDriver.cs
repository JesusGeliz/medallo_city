using System.Collections.Generic;
using MedalloCity.Core;
using UnityEngine;

namespace MedalloCity.Player
{
    /// <summary>
    /// Conecta el movimiento del jugador con las animaciones del modelo.
    /// Va en el objeto raíz (Player), el que tiene el CharacterController. El modelo del personaje
    /// es un hijo con su propio Animator, así que se busca en los hijos.
    /// Cada cuadro envía la velocidad horizontal (m/s) al parámetro "Speed" del Animator,
    /// con un suavizado corto para que el paso entre quieto y caminar no sea brusco (más largo agachado).
    /// Al empezar un salto activa un trigger según el tipo: "Jump" (en el sitio), "JumpStanding"
    /// (hacia adelante, cuando hay intención de moverse) o "JumpRunning" (corriendo). Si poco después el
    /// Animator no entró a ningún estado de salto (por ejemplo porque estaba en plena mezcla de otra
    /// transición, o en un estado sin flecha hacia los saltos), los triggers se cancelan y el
    /// Animator se manda directo al clip del salto, para que la animación no salga tarde.
    /// Al dar la vuelta corriendo activa el trigger "TurnAround" (clip original) o "TurnAroundMirror"
    /// (clip espejo), según hacia qué lado gira el cuerpo. Si el Animator no entra al giro poco después,
    /// el trigger se cancela (así la animación no sale tarde, cuando el cuerpo ya giró).
    /// Al agacharse o levantarse cambia el parámetro bool "Crouching".
    /// Al levantarse del agachado para correr sube el bool "CrouchRunStarting", que lleva a la arrancada
    /// tipo corredor de pista; el bool baja solo al entrar al estado de la arrancada. Mientras el
    /// Animator está en la arrancada (o entrando o saliendo de ella), Speed vale crouchRunStartExitSpeed,
    /// así el clip conecta directo con la animación de correr y no pasa por la de caminar.
    /// Mientras el jugador viene corriendo y baja de velocidad, el bool "RunDecelerating" vale verdadero
    /// (el Animator lo usa para el trote al frenar).
    /// Mientras el jugador acelera de caminar hacia correr, de pie y en línea recta, el bool
    /// "RunAccelerating" vale verdadero (el Animator lo usa para el trote de arranque, estado Standard Run).
    /// Al terminar el trote con la palanca suelta se activa el trigger "RunToStop" (estado Run to Stop, el
    /// último paso al parar corriendo). RunDecelerating se mantiene arriba hasta que el Animator entra a ese
    /// estado (o se cancela el trigger), para que la flecha del trote hacia caminar no gane a la del trigger.
    /// Si existe el bool "RunToStopActive", vale verdadero desde que empieza ese frenado y baja al empujar la
    /// palanca de nuevo, al llegar el clip a runToStopEndFraction o al salir del estado.
    /// Al soltar la palanca caminando se activa el trigger "StopWalking" (estado Stop Walking, el frenado
    /// al parar caminando); si el Animator no entra al estado poco después, el trigger se cancela.
    /// Además, si existe el bool "StopWalkingActive", vale verdadero desde que empieza el frenado y baja al
    /// empujar la palanca de nuevo, al llegar el clip a stopWalkEndFraction o al salir del estado. La flecha
    /// de regreso del Animator (Stop Walking a de pie) puede usarlo como condición para cortar el clip.
    /// El Animator no aplica root motion: el cuerpo lo mueve y lo gira el código.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerAnimationDriver : MonoBehaviour
    {
        // Nombres de los parámetros que deben existir en el Animator Controller.
        private const string SpeedParameterName = "Speed";
        private const string JumpTriggerName = "Jump";
        private const string JumpForwardTriggerName = "JumpStanding";
        private const string JumpRunningTriggerName = "JumpRunning";
        private const string TurnAroundTriggerName = "TurnAround";
        private const string TurnAroundMirrorTriggerName = "TurnAroundMirror";
        private const string CrouchingParameterName = "Crouching";
        private const string CrouchRunStartingParameterName = "CrouchRunStarting";
        private const string RunDeceleratingParameterName = "RunDecelerating";
        private const string RunAcceleratingParameterName = "RunAccelerating";
        private const string RunToStopTriggerName = "RunToStop";
        private const string RunToStopActiveParameterName = "RunToStopActive";
        private const string StopWalkingTriggerName = "StopWalking";
        private const string StopWalkingActiveParameterName = "StopWalkingActive";

        // Por debajo de este valor se considera que la palanca está suelta.
        private const float MinInputSqrMagnitude = 0.0001f;

        // Tope de seguridad: si el Animator no entra al estado de la arrancada en este tiempo (s),
        // el bool CrouchRunStarting se baja igual para que no bloquee el levantarse normal.
        private const float CrouchRunStartTimeout = 1f;

        // Si el Animator no entra al giro de 180 en este tiempo (s) después de pedirlo, el trigger se
        // cancela. Un poco más que TurnEntryGrace del Player Controller (0.2 s).
        private const float TurnTriggerTimeout = 0.35f;

        // Si el Animator no entra al estado Stop Walking en este tiempo (s) después de pedirlo, el
        // trigger se cancela (así no queda guardado y sale tarde).
        private const float StopWalkTriggerTimeout = 0.35f;

        // Lo mismo para el estado Run to Stop (el último paso al parar corriendo). La transición desde el
        // trote suele ser inmediata, así que si no entra en este tiempo se cancela.
        private const float RunToStopTriggerTimeout = 0.35f;

        // Si el Animator no entra a un estado de salto en este tiempo (s) después de pedir el salto, se
        // cancelan los triggers y se manda directo al clip del salto. Desde el Blend Tree de pie la flecha
        // entra en pocos cuadros; si pasa más tiempo, el Animator está en plena mezcla de otra transición o en
        // un estado sin flecha al salto.
        private const float JumpTriggerTimeout = 0.12f;

        // Duración (s) de la mezcla al forzar la entrada al clip del salto.
        private const float ForcedJumpCrossFade = 0.1f;

        private static readonly int SpeedHash = Animator.StringToHash(SpeedParameterName);
        private static readonly int JumpHash = Animator.StringToHash(JumpTriggerName);
        private static readonly int JumpForwardHash = Animator.StringToHash(JumpForwardTriggerName);
        private static readonly int JumpRunningHash = Animator.StringToHash(JumpRunningTriggerName);
        private static readonly int TurnAroundHash = Animator.StringToHash(TurnAroundTriggerName);
        private static readonly int TurnAroundMirrorHash = Animator.StringToHash(TurnAroundMirrorTriggerName);
        private static readonly int CrouchingHash = Animator.StringToHash(CrouchingParameterName);
        private static readonly int CrouchRunStartingHash = Animator.StringToHash(CrouchRunStartingParameterName);
        private static readonly int RunDeceleratingHash = Animator.StringToHash(RunDeceleratingParameterName);
        private static readonly int RunAcceleratingHash = Animator.StringToHash(RunAcceleratingParameterName);
        private static readonly int RunToStopHash = Animator.StringToHash(RunToStopTriggerName);
        private static readonly int RunToStopActiveHash = Animator.StringToHash(RunToStopActiveParameterName);
        private static readonly int StopWalkingHash = Animator.StringToHash(StopWalkingTriggerName);
        private static readonly int StopWalkingActiveHash = Animator.StringToHash(StopWalkingActiveParameterName);

        [Tooltip("Segundos que tarda en acercarse al valor real de velocidad. Más alto = transición más suave.")]
        [SerializeField, Min(0f)] private float speedDampTime = 0.1f;

        [Tooltip("Lo mismo que Speed Damp Time pero mientras se está agachado: segundos que tarda el paso de quieto a caminar agachado (y al revés). Más alto = más fluido. Va junto con Crouch Acceleration del Player Controller.")]
        [SerializeField, Min(0f)] private float crouchSpeedDampTime = 0.25f;

        [Tooltip("Nombres exactos de los estados de salto en el Animator Controller (los cuadros de cada salto). Cada salto nuevo que se agregue al Animator va aquí.")]
        [SerializeField] private string[] jumpStateNames = { "Jumping", "Forward Jump" };

        [Tooltip("Nombre exacto del estado del salto corriendo en el Animator Controller (el cuadro que se llama Jump).")]
        [SerializeField] private string runningJumpStateName = "Jump";

        [Tooltip("Nombre exacto del estado del salto en el sitio (el del trigger Jump). Solo se usa como respaldo: si el Animator no entra solo al salto (estaba en plena mezcla o en un estado sin flecha hacia él), se manda directo a este cuadro. Si el nombre no existe, no hay respaldo para ese salto.")]
        [SerializeField] private string inPlaceJumpStateName = "Jumping";

        [Tooltip("Nombre exacto del estado del salto hacia adelante (el del trigger JumpStanding). Solo se usa como respaldo, igual que In Place Jump State Name.")]
        [SerializeField] private string forwardJumpStateName = "Forward Jump";

        [Tooltip("Diagnóstico: si está marcada, cada vez que el respaldo manda el Animator directo al clip del salto sale un aviso amarillo en la Consola (una vez por clip), diciendo desde qué clip estaba. Desmarcada (lo normal), el respaldo funciona igual pero en silencio.")]
        [SerializeField] private bool logForcedJumps;

        [Tooltip("Nombre exacto del estado del giro de 180 en el Animator Controller (el cuadro del clip Running Turn 180).")]
        [SerializeField] private string turnStateName = "Running Turn 180";

        [Tooltip("Nombre exacto del estado del giro de 180 espejo en el Animator Controller (el cuadro del clip espejo). Si no existe, siempre se usa el clip original.")]
        [SerializeField] private string turnMirrorStateName = "Running Turn 180 (1)";

        [Tooltip("Nombre exacto del estado de la arrancada tipo corredor de pista en el Animator Controller (el cuadro del clip Crouched To Sprinting de Mixamo). Se copia tal cual del cuadro, con las mayúsculas y los espacios.")]
        [SerializeField] private string crouchRunStartStateName = "Crouched To Sprinting";

        [Tooltip("Nombre exacto del estado del frenado al parar caminando en el Animator Controller (el cuadro del clip Stop Walking de Mixamo).")]
        [SerializeField] private string stopWalkingStateName = "Stop Walking";

        [Tooltip("Frenado al parar caminando: parte del clip Stop Walking (0 a 1) a la que se corta para volver a estar de pie, para no esperar la pausa del final del clip. Sirve si en el Animator la flecha de regreso (Stop Walking a de pie) no tiene Has Exit Time y tiene la condición StopWalkingActive = false. Más bajo = corta antes; más alto = deja sonar más del clip. Se ajusta probando.")]
        [SerializeField, Range(0.2f, 1f)] private float stopWalkEndFraction = 0.7f;

        [Tooltip("Nombre exacto del estado del último paso al parar corriendo en el Animator Controller (el cuadro del clip Run to Stop de Mixamo). Se copia tal cual del cuadro, con las mayúsculas y los espacios (en este proyecto el cuadro se llama Run To Stop).")]
        [SerializeField] private string runToStopStateName = "Run To Stop";

        [Tooltip("Último paso al parar corriendo: parte del clip Run to Stop (0 a 1) a la que se corta para volver a estar de pie. Sirve si en el Animator la flecha de regreso (Run to Stop a de pie) no tiene Has Exit Time y tiene la condición RunToStopActive = false. Más bajo = corta antes; más alto = deja sonar más del clip. Se ajusta probando.")]
        [SerializeField, Range(0.2f, 1f)] private float runToStopEndFraction = 0.75f;

        [Tooltip("Valor que recibe Speed mientras el Animator está en la arrancada (o entrando o saliendo de ella) (m/s). Debe ser la velocidad a la que el Blend Tree de pie ya muestra la carrera completa (6.5, igual que Run Speed del Player Controller). Así la arrancada conecta directo con la animación de correr, sin pasar por la de caminar. Si al salir se ve un trote en vez de carrera, súbelo; si se ve demasiado rápido, bájalo.")]
        [SerializeField, Min(0f)] private float crouchRunStartExitSpeed = 6.5f;

        private CharacterController controller;
        private PlayerController playerController;
        private Animator animator;
        private bool crouchRunStartPending;
        private float crouchRunStartTimer;
        private bool turnTriggerPending;
        private float turnTriggerTimer;
        private bool stopWalkTriggerPending;
        private float stopWalkTriggerTimer;
        private bool stopWalkActive;
        private bool runToStopTriggerPending;
        private float runToStopTriggerTimer;
        private bool runToStopActive;
        private bool jumpTriggerPending;
        private float jumpTriggerTimer;
        private JumpKind pendingJumpKind;
        private readonly HashSet<string> warnedForcedJumpClips = new HashSet<string>();

        /// <summary>Verdadero si el Animator Controller tiene el estado del giro de 180 con el nombre esperado.</summary>
        public bool HasTurnState { get; private set; }

        /// <summary>Verdadero si el Animator Controller tiene el estado del giro espejo con el nombre esperado.</summary>
        public bool HasMirrorTurnState { get; private set; }

        /// <summary>Verdadero si el Animator tiene el estado de la arrancada y el bool CrouchRunStarting.</summary>
        public bool HasCrouchRunStart { get; private set; }

        /// <summary>Verdadero si el Animator tiene el bool RunDecelerating (trote al frenar corriendo).</summary>
        public bool HasRunDecelerating { get; private set; }

        /// <summary>Verdadero si el Animator tiene el bool RunAccelerating (trote de arranque al acelerar hacia correr).</summary>
        public bool HasRunAccelerating { get; private set; }

        /// <summary>Verdadero si el Animator tiene el estado Stop Walking y el trigger StopWalking.</summary>
        public bool HasStopWalking { get; private set; }

        /// <summary>Verdadero si el Animator tiene el bool StopWalkingActive (para cortar el clip Stop Walking).</summary>
        public bool HasStopWalkingActive { get; private set; }

        /// <summary>Verdadero si el Animator tiene el estado Run to Stop y el trigger RunToStop.</summary>
        public bool HasRunToStop { get; private set; }

        /// <summary>Verdadero si el Animator tiene el bool RunToStopActive (para cortar el clip Run to Stop).</summary>
        public bool HasRunToStopActive { get; private set; }

        /// <summary>
        /// Verdadero mientras la arrancada tipo corredor de pista está por empezar, suena o está entrando o
        /// saliendo. Sirve para no permitir agacharse en medio de ella.
        /// </summary>
        public bool CrouchRunStartActive
        {
            get
            {
                if (animator == null || !HasCrouchRunStart)
                {
                    return false;
                }

                return crouchRunStartPending || IsInCrouchRunStartClip();
            }
        }

        /// <summary>
        /// Verdadero solo cuando el Animator está de verdad en el estado de la arrancada, o entrando o
        /// saliendo de él (no cuenta el instante en que solo está pedida).
        /// </summary>
        private bool IsInCrouchRunStartClip()
        {
            if (animator == null || !HasCrouchRunStart)
            {
                return false;
            }

            if (animator.GetCurrentAnimatorStateInfo(0).IsName(crouchRunStartStateName))
            {
                return true;
            }

            return animator.IsInTransition(0)
                && animator.GetNextAnimatorStateInfo(0).IsName(crouchRunStartStateName);
        }

        /// <summary>
        /// Verdadero cuando el Animator está en el estado Stop Walking, o entrando a él.
        /// </summary>
        private bool IsInStopWalkingClip()
        {
            if (animator == null || !HasStopWalking)
            {
                return false;
            }

            if (animator.GetCurrentAnimatorStateInfo(0).IsName(stopWalkingStateName))
            {
                return true;
            }

            return animator.IsInTransition(0)
                && animator.GetNextAnimatorStateInfo(0).IsName(stopWalkingStateName);
        }

        /// <summary>
        /// Verdadero cuando el Animator está en el estado Run to Stop, o entrando a él.
        /// </summary>
        private bool IsInRunToStopClip()
        {
            if (animator == null || !HasRunToStop)
            {
                return false;
            }

            if (animator.GetCurrentAnimatorStateInfo(0).IsName(runToStopStateName))
            {
                return true;
            }

            return animator.IsInTransition(0)
                && animator.GetNextAnimatorStateInfo(0).IsName(runToStopStateName);
        }

        /// <summary>
        /// Verdadero mientras el Animator está en el estado del giro de 180 (original o espejo), o entrando a él.
        /// </summary>
        public bool TurnAnimationActive
        {
            get
            {
                if (animator == null || !HasTurnState)
                {
                    return false;
                }

                if (IsTurnState(animator.GetCurrentAnimatorStateInfo(0)))
                {
                    return true;
                }

                return animator.IsInTransition(0) && IsTurnState(animator.GetNextAnimatorStateInfo(0));
            }
        }

        /// <summary>
        /// Verdadero mientras el Animator está en un estado de salto, o entrando o saliendo de él.
        /// Sirve para no aceptar otro salto hasta que la animación anterior terminó de verdad.
        /// </summary>
        public bool JumpAnimationBusy
        {
            get
            {
                if (animator == null)
                {
                    return false;
                }

                AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
                if (IsJumpState(current))
                {
                    return true;
                }

                return animator.IsInTransition(0) && IsJumpState(animator.GetNextAnimatorStateInfo(0));
            }
        }

        /// <summary>
        /// Verdadero mientras la animación de salto todavía debe mantener quieto el cuerpo: desde que
        /// entra al estado de salto hasta que lleva releaseFraction (0 a 1) de su recorrido, o
        /// empieza a salir hacia otro estado. Después el personaje puede volver a moverse aunque la
        /// animación siga terminando.
        /// </summary>
        public bool JumpAnimationHoldsBody(float releaseFraction)
        {
            if (animator == null)
            {
                return false;
            }

            AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
            bool inTransition = animator.IsInTransition(0);

            if (inTransition && !IsJumpState(current) && IsJumpState(animator.GetNextAnimatorStateInfo(0)))
            {
                // Entrando al salto.
                return true;
            }

            if (IsJumpState(current))
            {
                // Saliendo del salto: ya se suelta. Si no, se suelta al llegar a releaseFraction.
                return !inTransition && current.normalizedTime < releaseFraction;
            }

            return false;
        }

        private bool IsTurnState(AnimatorStateInfo state)
        {
            return state.IsName(turnStateName) || (HasMirrorTurnState && state.IsName(turnMirrorStateName));
        }

        private bool IsJumpState(AnimatorStateInfo state)
        {
            if (state.IsName(runningJumpStateName))
            {
                return true;
            }

            for (int i = 0; i < jumpStateNames.Length; i++)
            {
                if (state.IsName(jumpStateNames[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasBoolParameter(int nameHash)
        {
            return HasParameter(nameHash, AnimatorControllerParameterType.Bool);
        }

        private bool HasParameter(int nameHash, AnimatorControllerParameterType type)
        {
            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == nameHash && parameters[i].type == type)
                {
                    return true;
                }
            }

            return false;
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            playerController = GetComponent<PlayerController>();
            animator = GetComponentInChildren<Animator>();

            if (animator == null)
            {
                Debug.LogWarning(
                    "PlayerAnimationDriver: no se encontró ningún Animator en los hijos de " + name +
                    ". Pon el modelo del personaje dentro de este objeto.", this);
                return;
            }

            // El cuerpo se mueve y gira por código. Si el Animator aplicara también el giro de los
            // clips (root motion), el modelo giraría dos veces o quedaría torcido respecto al cuerpo.
            animator.applyRootMotion = false;

            HasTurnState = animator.HasState(0, Animator.StringToHash(turnStateName));
            if (!HasTurnState)
            {
                Debug.LogWarning(
                    "PlayerAnimationDriver: el Animator no tiene un estado llamado '" + turnStateName +
                    "'. El giro de 180 usará un tiempo fijo en vez de seguir la animación. Revisa el nombre del cuadro en el Animator.", this);
            }

            HasMirrorTurnState = animator.HasState(0, Animator.StringToHash(turnMirrorStateName));
            if (!HasMirrorTurnState)
            {
                Debug.LogWarning(
                    "PlayerAnimationDriver: el Animator no tiene un estado llamado '" + turnMirrorStateName +
                    "'. Los giros de 180 usarán siempre el clip original. Revisa el nombre del cuadro del clip espejo en el Animator.", this);
            }

            bool hasStartState = animator.HasState(0, Animator.StringToHash(crouchRunStartStateName));
            bool hasStartParameter = HasBoolParameter(CrouchRunStartingHash);
            HasCrouchRunStart = hasStartState && hasStartParameter;
            if (!HasCrouchRunStart)
            {
                // Hasta que el Animator tenga las dos cosas, el personaje se levanta normal al correr.
                Debug.LogWarning(
                    "PlayerAnimationDriver: la arrancada de corredor de pista está apagada. Estado '" + crouchRunStartStateName +
                    "' en el Animator: " + (hasStartState ? "sí" : "NO") +
                    ". Parámetro bool '" + CrouchRunStartingParameterName + "': " + (hasStartParameter ? "sí" : "NO") + ".", this);
            }

            HasRunDecelerating = HasBoolParameter(RunDeceleratingHash);
            if (!HasRunDecelerating)
            {
                // Hasta que exista el parámetro, al frenar corriendo no hay trote (todo lo demás funciona igual).
                Debug.LogWarning(
                    "PlayerAnimationDriver: el trote al frenar corriendo está apagado. Falta el parámetro bool '" +
                    RunDeceleratingParameterName + "' en el Animator.", this);
            }

            HasRunAccelerating = HasBoolParameter(RunAcceleratingHash);
            if (!HasRunAccelerating)
            {
                // Hasta que exista el parámetro, al acelerar de caminar a correr no hay trote de arranque (todo lo demás funciona igual).
                Debug.LogWarning(
                    "PlayerAnimationDriver: el trote de arranque al acelerar hacia correr está apagado. Falta el parámetro bool '" +
                    RunAcceleratingParameterName + "' en el Animator.", this);
            }

            bool hasStopState = animator.HasState(0, Animator.StringToHash(stopWalkingStateName));
            bool hasStopParameter = HasParameter(StopWalkingHash, AnimatorControllerParameterType.Trigger);
            HasStopWalking = hasStopState && hasStopParameter;
            if (!HasStopWalking)
            {
                // Hasta que el Animator tenga las dos cosas, al soltar la palanca caminando no hay frenado animado.
                Debug.LogWarning(
                    "PlayerAnimationDriver: el frenado al parar caminando está apagado. Estado '" + stopWalkingStateName +
                    "' en el Animator: " + (hasStopState ? "sí" : "NO") +
                    ". Parámetro trigger '" + StopWalkingTriggerName + "': " + (hasStopParameter ? "sí" : "NO") + ".", this);
            }

            HasStopWalkingActive = HasBoolParameter(StopWalkingActiveHash);
            if (HasStopWalking && !HasStopWalkingActive)
            {
                // Sin este bool el frenado funciona, pero el clip no se corta al empujar la palanca ni antes de su pausa final.
                Debug.LogWarning(
                    "PlayerAnimationDriver: falta el parámetro bool '" + StopWalkingActiveParameterName +
                    "' en el Animator. El frenado al parar caminando funciona, pero el clip no se corta al empujar la palanca.", this);
            }

            bool hasRunStopState = animator.HasState(0, Animator.StringToHash(runToStopStateName));
            bool hasRunStopParameter = HasParameter(RunToStopHash, AnimatorControllerParameterType.Trigger);
            HasRunToStop = hasRunStopState && hasRunStopParameter;
            if (!HasRunToStop)
            {
                // Hasta que el Animator tenga las dos cosas, al terminar el trote no hay último paso animado.
                Debug.LogWarning(
                    "PlayerAnimationDriver: el último paso al parar corriendo está apagado. Estado '" + runToStopStateName +
                    "' en el Animator: " + (hasRunStopState ? "sí" : "NO") +
                    ". Parámetro trigger '" + RunToStopTriggerName + "': " + (hasRunStopParameter ? "sí" : "NO") + ".", this);
            }

            HasRunToStopActive = HasBoolParameter(RunToStopActiveHash);
            if (HasRunToStop && !HasRunToStopActive)
            {
                // Sin este bool el último paso funciona, pero el clip no se corta al empujar la palanca ni antes de su final.
                Debug.LogWarning(
                    "PlayerAnimationDriver: falta el parámetro bool '" + RunToStopActiveParameterName +
                    "' en el Animator. El último paso al parar corriendo funciona, pero el clip no se corta al empujar la palanca.", this);
            }
        }

        private void OnEnable()
        {
            playerController.Jumped += OnJumped;
            playerController.TurnedAround += OnTurnedAround;
            playerController.CrouchChanged += OnCrouchChanged;
            playerController.CrouchRunStarted += OnCrouchRunStarted;
            playerController.StoppedWalking += OnStoppedWalking;
            playerController.StoppedRunning += OnStoppedRunning;
        }

        private void OnDisable()
        {
            playerController.Jumped -= OnJumped;
            playerController.TurnedAround -= OnTurnedAround;
            playerController.CrouchChanged -= OnCrouchChanged;
            playerController.CrouchRunStarted -= OnCrouchRunStarted;
            playerController.StoppedWalking -= OnStoppedWalking;
            playerController.StoppedRunning -= OnStoppedRunning;
        }

        private void Update()
        {
            if (animator == null)
            {
                return;
            }

            // Solo cuenta el movimiento sobre el piso; subir o caer no es "caminar".
            Vector3 horizontalVelocity = controller.velocity;
            horizontalVelocity.y = 0f;
            float actualSpeed = horizontalVelocity.magnitude;

            if (IsInCrouchRunStartClip() && actualSpeed < crouchRunStartExitSpeed)
            {
                // Durante la arrancada el cuerpo todavía va lento, pero el clip termina ya corriendo: Speed
                // vale la velocidad de carrera para que al salir entre directo a la animación de correr.
                animator.SetFloat(SpeedHash, crouchRunStartExitSpeed);
            }
            else
            {
                float dampTime = playerController.IsCrouching ? crouchSpeedDampTime : speedDampTime;
                animator.SetFloat(SpeedHash, actualSpeed, dampTime, Time.deltaTime);
            }

            if (HasRunDecelerating)
            {
                // Mientras el trigger RunToStop espera a que el Animator entre a Run to Stop, el trote sigue
                // activo: así la flecha del trote hacia caminar no puede ganar a la del trigger.
                animator.SetBool(RunDeceleratingHash, playerController.IsRunDecelerating || runToStopTriggerPending);
            }

            if (HasRunAccelerating)
            {
                animator.SetBool(RunAcceleratingHash, playerController.IsRunAccelerating);
            }

            UpdateCrouchRunStart();
            UpdateTurnTrigger();
            UpdateJumpTrigger();
            UpdateStopWalkTrigger();
            UpdateStopWalkActive();
            UpdateRunToStopTrigger();
            UpdateRunToStopActive();
        }

        /// <summary>
        /// El bool CrouchRunStarting se baja en cuanto el Animator entra (o empieza a entrar) al estado
        /// de la arrancada, o pasado el tope de seguridad. Así no se queda arriba bloqueando la
        /// transición normal de agachado a de pie.
        /// </summary>
        private void UpdateCrouchRunStart()
        {
            if (!crouchRunStartPending)
            {
                return;
            }

            crouchRunStartTimer -= Time.deltaTime;

            if (IsInCrouchRunStartClip() || crouchRunStartTimer <= 0f)
            {
                crouchRunStartPending = false;
                animator.SetBool(CrouchRunStartingHash, false);
            }
        }

        /// <summary>
        /// Vigila el trigger del giro de 180: si el Animator no entra al giro poco después de pedirlo (por
        /// ejemplo porque justo estaba en otro estado, como el trote), el trigger se cancela. Si se dejara
        /// guardado, la animación del pie de apoyo saldría tarde, cuando el cuerpo ya giró y avanzó.
        /// </summary>
        private void UpdateTurnTrigger()
        {
            if (!turnTriggerPending)
            {
                return;
            }

            if (TurnAnimationActive)
            {
                turnTriggerPending = false;
                return;
            }

            turnTriggerTimer -= Time.deltaTime;
            if (turnTriggerTimer <= 0f)
            {
                turnTriggerPending = false;
                animator.ResetTrigger(TurnAroundHash);
                animator.ResetTrigger(TurnAroundMirrorHash);
            }
        }

        /// <summary>
        /// Vigila los triggers del salto: si poco después de pedirlo el Animator no está en (ni entrando a) un
        /// estado de salto, es que estaba en plena mezcla de otra transición o en un estado sin flecha hacia
        /// el salto. Entonces los triggers se cancelan, para que no queden guardados y salgan tarde, y el
        /// Animator se manda directo al clip del salto. El aviso en la Consola solo sale si logForcedJumps
        /// está marcada.
        /// </summary>
        private void UpdateJumpTrigger()
        {
            if (!jumpTriggerPending)
            {
                return;
            }

            if (JumpAnimationBusy)
            {
                jumpTriggerPending = false;
                return;
            }

            jumpTriggerTimer -= Time.deltaTime;
            if (jumpTriggerTimer > 0f)
            {
                return;
            }

            jumpTriggerPending = false;
            animator.ResetTrigger(JumpHash);
            animator.ResetTrigger(JumpForwardHash);
            animator.ResetTrigger(JumpRunningHash);

            string stateName;
            switch (pendingJumpKind)
            {
                case JumpKind.Running:
                    stateName = runningJumpStateName;
                    break;
                case JumpKind.Forward:
                    stateName = forwardJumpStateName;
                    break;
                default:
                    stateName = inPlaceJumpStateName;
                    break;
            }

            int stateHash = Animator.StringToHash(stateName);
            if (!animator.HasState(0, stateHash))
            {
                return;
            }

            if (logForcedJumps)
            {
                // Diagnóstico: desde qué clip no había flecha hacia el salto (una vez por clip).
                AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(0);
                string clipName = clips.Length > 0 && clips[0].clip != null ? clips[0].clip.name : "?";
                if (warnedForcedJumpClips.Add(clipName))
                {
                    Debug.LogWarning(
                        "PlayerAnimationDriver: el Animator no entró al salto '" + stateName +
                        "' (estaba en el clip '" + clipName + "'). Se forzó la entrada directa.", this);
                }
            }

            animator.CrossFadeInFixedTime(stateHash, ForcedJumpCrossFade, 0);
        }

        /// <summary>
        /// Vigila el trigger StopWalking: si el Animator no entra al estado Stop Walking poco después de
        /// pedirlo, el trigger se cancela para que no quede guardado y salga tarde.
        /// </summary>
        private void UpdateStopWalkTrigger()
        {
            if (!stopWalkTriggerPending)
            {
                return;
            }

            if (IsInStopWalkingClip())
            {
                stopWalkTriggerPending = false;
                return;
            }

            stopWalkTriggerTimer -= Time.deltaTime;
            if (stopWalkTriggerTimer <= 0f)
            {
                stopWalkTriggerPending = false;
                animator.ResetTrigger(StopWalkingHash);
            }
        }

        /// <summary>
        /// El bool StopWalkingActive vale verdadero desde que empieza el frenado al caminar y baja cuando se
        /// empuja la palanca de nuevo, cuando el clip llega a stopWalkEndFraction (así no se espera la pausa
        /// del final) o cuando el Animator ya no está en el estado Stop Walking.
        /// </summary>
        private void UpdateStopWalkActive()
        {
            if (!stopWalkActive)
            {
                return;
            }

            bool finished = false;
            if (GameInput.Move.sqrMagnitude > MinInputSqrMagnitude)
            {
                finished = true;
            }
            else if (!stopWalkTriggerPending)
            {
                if (!IsInStopWalkingClip())
                {
                    finished = true;
                }
                else
                {
                    AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
                    if (current.IsName(stopWalkingStateName)
                        && !animator.IsInTransition(0)
                        && current.normalizedTime >= stopWalkEndFraction)
                    {
                        finished = true;
                    }
                }
            }

            if (finished)
            {
                stopWalkActive = false;
                animator.SetBool(StopWalkingActiveHash, false);
            }
        }

        /// <summary>
        /// Vigila el trigger RunToStop: si el Animator no entra al estado Run to Stop poco después de pedirlo
        /// (por ejemplo porque no estaba en el trote), el trigger se cancela para que no quede guardado y
        /// salga tarde. Mientras está pendiente, RunDecelerating se mantiene arriba (ver Update).
        /// </summary>
        private void UpdateRunToStopTrigger()
        {
            if (!runToStopTriggerPending)
            {
                return;
            }

            if (IsInRunToStopClip())
            {
                runToStopTriggerPending = false;
                return;
            }

            runToStopTriggerTimer -= Time.deltaTime;
            if (runToStopTriggerTimer <= 0f)
            {
                runToStopTriggerPending = false;
                animator.ResetTrigger(RunToStopHash);
            }
        }

        /// <summary>
        /// El bool RunToStopActive vale verdadero desde que empieza el último paso al parar corriendo y baja
        /// cuando se empuja la palanca de nuevo, cuando el clip llega a runToStopEndFraction o cuando el
        /// Animator ya no está en el estado Run to Stop.
        /// </summary>
        private void UpdateRunToStopActive()
        {
            if (!runToStopActive)
            {
                return;
            }

            bool finished = false;
            if (GameInput.Move.sqrMagnitude > MinInputSqrMagnitude)
            {
                finished = true;
            }
            else if (!runToStopTriggerPending)
            {
                if (!IsInRunToStopClip())
                {
                    finished = true;
                }
                else
                {
                    AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
                    if (current.IsName(runToStopStateName)
                        && !animator.IsInTransition(0)
                        && current.normalizedTime >= runToStopEndFraction)
                    {
                        finished = true;
                    }
                }
            }

            if (finished)
            {
                runToStopActive = false;
                animator.SetBool(RunToStopActiveHash, false);
            }
        }

        private void OnStoppedWalking()
        {
            if (animator == null || !HasStopWalking)
            {
                return;
            }

            animator.SetTrigger(StopWalkingHash);
            stopWalkTriggerPending = true;
            stopWalkTriggerTimer = StopWalkTriggerTimeout;

            if (HasStopWalkingActive)
            {
                stopWalkActive = true;
                animator.SetBool(StopWalkingActiveHash, true);
            }
        }

        private void OnStoppedRunning()
        {
            if (animator == null || !HasRunToStop)
            {
                return;
            }

            animator.SetTrigger(RunToStopHash);
            runToStopTriggerPending = true;
            runToStopTriggerTimer = RunToStopTriggerTimeout;

            if (HasRunToStopActive)
            {
                runToStopActive = true;
                animator.SetBool(RunToStopActiveHash, true);
            }
        }

        private void OnCrouchRunStarted()
        {
            if (animator == null || !HasCrouchRunStart)
            {
                return;
            }

            crouchRunStartPending = true;
            crouchRunStartTimer = CrouchRunStartTimeout;
            animator.SetBool(CrouchRunStartingHash, true);
        }

        private void OnCrouchChanged(bool crouching)
        {
            if (animator == null)
            {
                return;
            }

            animator.SetBool(CrouchingHash, crouching);

            // Si se vuelve a agachar con una arrancada todavía pedida, se cancela: no hay nada que arrancar.
            if (crouching && crouchRunStartPending)
            {
                crouchRunStartPending = false;
                animator.SetBool(CrouchRunStartingHash, false);
            }
        }

        private void OnTurnedAround(bool mirrored)
        {
            if (animator == null)
            {
                return;
            }

            // Se limpia el trigger del otro clip para que no quede uno guardado esperando.
            animator.ResetTrigger(TurnAroundHash);
            animator.ResetTrigger(TurnAroundMirrorHash);

            if (mirrored && HasMirrorTurnState)
            {
                animator.SetTrigger(TurnAroundMirrorHash);
            }
            else
            {
                animator.SetTrigger(TurnAroundHash);
            }

            turnTriggerPending = true;
            turnTriggerTimer = TurnTriggerTimeout;
        }

        private void OnJumped(JumpKind kind)
        {
            if (animator == null)
            {
                return;
            }

            // Se limpian los triggers de los otros saltos para que no quede uno guardado esperando.
            animator.ResetTrigger(JumpHash);
            animator.ResetTrigger(JumpForwardHash);
            animator.ResetTrigger(JumpRunningHash);

            // Los frenados y el giro que estuvieran pendientes se cancelan: saltar los reemplaza, y si
            // quedaran guardados saldrían al aterrizar.
            animator.ResetTrigger(StopWalkingHash);
            animator.ResetTrigger(RunToStopHash);
            animator.ResetTrigger(TurnAroundHash);
            animator.ResetTrigger(TurnAroundMirrorHash);
            stopWalkTriggerPending = false;
            runToStopTriggerPending = false;
            turnTriggerPending = false;

            if (stopWalkActive)
            {
                stopWalkActive = false;
                animator.SetBool(StopWalkingActiveHash, false);
            }

            if (runToStopActive)
            {
                runToStopActive = false;
                animator.SetBool(RunToStopActiveHash, false);
            }

            switch (kind)
            {
                case JumpKind.Running:
                    animator.SetTrigger(JumpRunningHash);
                    break;
                case JumpKind.Forward:
                    animator.SetTrigger(JumpForwardHash);
                    break;
                default:
                    animator.SetTrigger(JumpHash);
                    break;
            }

            pendingJumpKind = kind;
            jumpTriggerPending = true;
            jumpTriggerTimer = JumpTriggerTimeout;
        }
    }
}
