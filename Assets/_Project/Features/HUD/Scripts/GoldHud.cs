using DeadCells.Currency;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    public sealed class GoldHud : MonoBehaviour
    {
        private const float PopDuration = 0.22f;

        [SerializeField] private GoldWallet _wallet;
        [SerializeField] private Text _amount;

        private int _lastBalance = -1;
        private float _popElapsed = PopDuration;

        public Text Amount => _amount;

        private void OnEnable()
        {
            if (_wallet == null)
                return;
            _wallet.Changed += Render;
            _lastBalance = _wallet.Balance;
            _popElapsed = PopDuration;
            Render(_wallet.Balance);
        }

        private void OnDisable()
        {
            if (_wallet != null)
                _wallet.Changed -= Render;
            if (_amount != null)
                _amount.transform.localScale = Vector3.one;
        }

        private void Update()
        {
            if (_popElapsed >= PopDuration || _amount == null)
                return;

            _popElapsed = Mathf.Min(PopDuration, _popElapsed + Time.unscaledDeltaTime);
            float t = _popElapsed / PopDuration;
            float scale = 1f + 0.22f * Mathf.Sin(t * Mathf.PI);
            _amount.transform.localScale = new Vector3(scale, scale, 1f);
        }

        private void Render(int balance)
        {
            if (_amount != null)
                _amount.text = balance.ToString();

            if (_lastBalance >= 0 && balance > _lastBalance)
                _popElapsed = 0f;
            _lastBalance = balance;
        }
    }
}
