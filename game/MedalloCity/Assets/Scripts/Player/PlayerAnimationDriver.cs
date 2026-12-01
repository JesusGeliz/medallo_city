using UnityEngine;

namespace MedalloCity.Player
{
    /// <summary>
    /// Conecta el movimiento del jugador con las animaciones del modelo.
    /// Va en el objeto raíz (Player), el que tiene el CharacterController. El modelo del personaje
    /// es un hijo con su propio Animator, así que se busca en los hijos.
    /// Cada cuadro envía la velocidad horizontal (m/s) al parámetro "Speed" del Animator,
    /// con un suavizado corto para que el paso entre quieto y caminar no sea brusco.
    /// Al empezar un salto activa un trigger: "Jump" (salto en el sitio) o "JumpStanding"
    /// (salto hacia adelante, cuando hay intención de moverse).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerAnimationDriver : MonoBehaviour
    {
        // Nombres de los parámetros que deben existir en el Animator Controller.
        private const string SpeedParameterName = "Speed";
        private const string JumpTriggerName = "Jump";
        private const string JumpForwardTriggerName = "JumpStanding";

        private static readonly int SpeedHash = Animator.StringToHash(SpeedParameterName);
        private static readonly int JumpHash = Animator.StringToHash(JumpTriggerName);
        private static readonly int JumpForwardHash = Animator.StringToHash(JumpForwardTriggerName);

        [Tooltip("Segundos que tarda en acercarse al valor real de velocidad. Más alto = transición más suave.")]
        [SerializeField, Min(0f)] private float speedDampTime = 0.1f;

        [Tooltip("Nombres exactos de los estados de salto en el Animator Controller (los cuadros de cada salto). Cada salto nuevo que se agregue al Animator va aquí.")]
        [SerializeField] private string[] jumpStateNames = { "Jumping", "Forward Jump" };

        private CharacterController controller;
        private PlayerController playerController;
        private Animator animator;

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

        private bool IsJumpState(AnimatorStateInfo state)
        {
            for (int i = 0; i < jumpStateNames.Length; i++)
            {
                if (state.IsName(jumpStateNames[i]))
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
            }
        }

        private void OnEnable()
        {
            playerController.Jumped += OnJumped;
        }

        private void OnDisable()
        {
            playerController.Jumped -= OnJumped;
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

            animator.SetFloat(SpeedHash, horizontalVelocity.magnitude, speedDampTime, Time.deltaTime);
        }

        private void OnJumped(bool forward)
        {
            if (animator == null)
            {
                return;
            }

            // Se limpia el trigger del otro salto para que no quede uno guardado esperando.
            animator.ResetTrigger(forward ? JumpHash : JumpForwardHash);
            animator.SetTrigger(forward ? JumpForwardHash : JumpHash);
        }
    }
}
