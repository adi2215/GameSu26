using UnityEngine.InputSystem;

namespace Adilet
{
    /// <summary>
    /// Действия ввода, собранные прямо в коде, чтобы болванка работала
    /// без настройки ассетов. Клавиатура + мышь и геймпад.
    /// </summary>
    public static class TestInput
    {
        public static InputAction CreateMove()
        {
            var action = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            action.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            action.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            action.AddBinding("<Gamepad>/leftStick");
            return action;
        }

        public static InputAction CreateButton(string name, params string[] bindings)
        {
            var action = new InputAction(name, InputActionType.Button);
            foreach (var binding in bindings)
                action.AddBinding(binding);
            return action;
        }

        public static InputAction CreateValue(string name, string expectedControlType, params string[] bindings)
        {
            var action = new InputAction(name, InputActionType.Value, expectedControlType: expectedControlType);
            foreach (var binding in bindings)
                action.AddBinding(binding);
            return action;
        }
    }
}
