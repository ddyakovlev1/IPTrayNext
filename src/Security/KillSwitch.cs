using System;
using System.Collections.Generic;
using System.Text;

namespace IPTray.Security
{
    public interface IKillSwitchEngine
    {
        void Enable(IReadOnlyList<WfpFilterSpec> filters);
        void Disable();
    }

    public sealed class KillSwitch
    {
        private readonly IKillSwitchEngine _engine;
        private readonly Func<IReadOnlyList<WfpFilterSpec>> _planProvider;
        private readonly Action<string, Exception> _logger;
        private string _signature;

        public KillSwitch(IKillSwitchEngine engine, Func<IReadOnlyList<WfpFilterSpec>> planProvider, Action<string, Exception> logger)
        {
            _engine = engine;
            _planProvider = planProvider;
            _logger = logger;
        }

        public bool IsOn { get; private set; }
        public string LastError { get; private set; }

        public bool Enable()
        {
            if (IsOn)
                return true;

            LastError = null;
            try
            {
                IReadOnlyList<WfpFilterSpec> filters = _planProvider();
                _engine.Enable(filters);
                _signature = Signature(filters);
                IsOn = true;
                return true;
            }
            catch (Exception ex)
            {
                try { _engine.Disable(); }
                catch { }
                IsOn = false;
                _signature = null;
                LastError = ex.Message;
                if (_logger != null)
                    _logger("Не удалось включить kill switch", ex);
                return false;
            }
        }

        public void Disable()
        {
            try { _engine.Disable(); }
            catch (Exception ex)
            {
                LastError = ex.Message;
                if (_logger != null)
                    _logger("Не удалось выключить kill switch", ex);
            }
            IsOn = false;
            _signature = null;
        }

        public void Refresh()
        {
            if (!IsOn)
                return;

            IReadOnlyList<WfpFilterSpec> filters = _planProvider();
            string signature = Signature(filters);
            if (string.Equals(signature, _signature, StringComparison.Ordinal))
                return;

            try
            {
                _engine.Enable(filters);
                _signature = signature;
                LastError = null;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                if (_logger != null)
                    _logger("Не удалось пересобрать фильтры kill switch", ex);
            }
        }

        private static string Signature(IReadOnlyList<WfpFilterSpec> filters)
        {
            StringBuilder builder = new StringBuilder();
            if (filters != null)
            {
                for (int i = 0; i < filters.Count; i++)
                {
                    WfpFilterSpec spec = filters[i];
                    builder.Append(spec.Layer).Append('|')
                        .Append(spec.Block ? 'B' : 'P').Append('|')
                        .Append(spec.Weight).Append('|')
                        .Append((int)spec.Condition).Append('|')
                        .Append(spec.Luid).Append('|')
                        .Append(spec.AppId ?? "").Append('|')
                        .Append(spec.Port).Append(';');
                }
            }
            return builder.ToString();
        }
    }
}
