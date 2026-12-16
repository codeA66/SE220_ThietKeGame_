using UnityEngine;
using UnityEngine.InputSystem;

namespace DeadCells.Player
{
    /// <summary>
    /// Reads the "Player" action map. Polled once per frame by PlayerController so input is
    /// always fresh before the state machine ticks.
    /// </summary>
    public class PlayerInputReader : MonoBehaviour
    {
        [SerializeField] private InputActionAsset _actions;

        private InputAction _move;
        private InputAction _jump;
        private InputAction _attack;
        private InputAction _roll;
        private InputAction _interact;
        private InputAction _equipSword;
        private InputAction _equipBow;
        private InputAction _crouch;
        private InputAction _useFlask;
        private bool _interactHeld;
        private bool _testSkipHeld;
        private bool _testUseFlaskPressed;

        public float MoveX { get; private set; }
        public float MoveY { get; private set; }
        public bool JumpPressed { get; private set; }
        public bool JumpHeld { get; private set; }
        public bool AttackPressed { get; private set; }
        public bool AttackHeld { get; private set; }
        public bool AttackReleased { get; private set; }
        public bool RollPressed { get; private set; }
        public bool InteractPressed { get; private set; }
        public bool EquipSwordPressed { get; private set; }
        public bool EquipBowPressed { get; private set; }
        public bool CrouchHeld { get; private set; }
        public bool UseFlaskPressed { get; private set; }
        public bool IsSkipHeld
        {
            get
            {
                if (_testSkipHeld || _interactHeld || JumpHeld)
                    return true;
                if (_jump != null && _jump.IsPressed())
                    return true;
                if (_interact != null && _interact.IsPressed())
                    return true;
                Keyboard kb = Keyboard.current;
                if (kb != null && (kb.enterKey.isPressed || kb.numpadEnterKey.isPressed || kb.spaceKey.isPressed || kb.eKey.isPressed))
                    return true;
                Gamepad gp = Gamepad.current;
                return gp != null && (gp.buttonSouth.isPressed || gp.buttonNorth.isPressed);
            }
        }

        public void SetSkipHeldForTests(bool held) => _testSkipHeld = held;

        public void SetUseFlaskPressedForTests(bool pressed)
        {
            _testUseFlaskPressed = pressed;
            UseFlaskPressed = pressed;
        }

        private void Awake()
        {
            var map = _actions.FindActionMap("Player", throwIfNotFound: true);
            _move = map.FindAction("Move", throwIfNotFound: true);
            _jump = map.FindAction("Jump", throwIfNotFound: true);
            _attack = map.FindAction("Attack", throwIfNotFound: true);
            _roll = map.FindAction("Roll", throwIfNotFound: true);
            _interact = map.FindAction("Interact", throwIfNotFound: true);
            _equipSword = map.FindAction("EquipSword", throwIfNotFound: true);
            _equipBow = map.FindAction("EquipBow", throwIfNotFound: true);
            _crouch = map.FindAction("Crouch", throwIfNotFound: false);
            _useFlask = map.FindAction("UseFlask", throwIfNotFound: false);
        }

        private void OnEnable()
        {
            if (_actions != null)
            {
                InputActionMap map = _actions.FindActionMap("Player");
                if (map != null)
                {
                    if (map.enabled)
                        map.Disable();
                    map.Enable();
                }
            }
        }

        private void OnDisable()
        {
            if (_actions != null)
                _actions.FindActionMap("Player")?.Disable();
            MoveX = 0f;
            MoveY = 0f;
            JumpPressed = JumpHeld = AttackPressed = AttackHeld = AttackReleased =
                RollPressed = InteractPressed = EquipSwordPressed = EquipBowPressed = CrouchHeld =
                UseFlaskPressed = false;
            _interactHeld = false;
            _testUseFlaskPressed = false;
        }

        public void Poll()
        {
            if (_move == null)
            {
                UseFlaskPressed = _testUseFlaskPressed;
                return;
            }
            var move = _move.ReadValue<Vector2>();
            MoveX = move.x;
            MoveY = move.y;
            JumpPressed = _jump.WasPressedThisFrame();
            JumpHeld = _jump.IsPressed();
            AttackPressed = _attack.WasPressedThisFrame();
            AttackHeld = _attack.IsPressed();
            AttackReleased = _attack.WasReleasedThisFrame();
            RollPressed = _roll.WasPressedThisFrame();
            InteractPressed = _interact.WasPressedThisFrame();
            _interactHeld = _interact != null && _interact.IsPressed();
            EquipSwordPressed = _equipSword.WasPressedThisFrame();
            EquipBowPressed = _equipBow.WasPressedThisFrame();
            CrouchHeld = _crouch != null && _crouch.IsPressed();
            UseFlaskPressed = _testUseFlaskPressed || (_useFlask != null && _useFlask.WasPressedThisFrame());
        }
    }
}
