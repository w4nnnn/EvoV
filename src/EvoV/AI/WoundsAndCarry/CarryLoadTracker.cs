using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    /// <summary>
    /// Pure tick-driven state machine tracking animation-dictionary load progress for a body
    /// carry attempt. Owns no native state so it can be exercised by the test project.
    /// </summary>
    internal sealed class CarryLoadTracker
    {
        private readonly List<string> _dicts = new List<string>(4);
        private readonly HashSet<string> _loaded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private long _deadlineMs;

        public void Begin(long nowMs, int timeoutMs, IEnumerable<string> dicts)
        {
            if (dicts == null)
            {
                throw new ArgumentNullException(nameof(dicts));
            }

            _dicts.Clear();
            _loaded.Clear();
            foreach (string dict in dicts)
            {
                if (string.IsNullOrEmpty(dict) || _dicts.Contains(dict))
                {
                    continue;
                }

                _dicts.Add(dict);
            }

            _deadlineMs = nowMs + Math.Max(0, timeoutMs);
        }

        public void Reset()
        {
            _dicts.Clear();
            _loaded.Clear();
            _deadlineMs = 0;
        }

        public bool IsLoaded(string dict)
        {
            return dict != null && _loaded.Contains(dict);
        }

        public void MarkLoaded(string dict)
        {
            if (dict != null)
            {
                _loaded.Add(dict);
            }
        }

        /// <summary>Returns true once every requested dictionary is reported loaded.</summary>
        public bool AllLoaded
        {
            get
            {
                for (int i = 0; i < _dicts.Count; i++)
                {
                    if (!_loaded.Contains(_dicts[i]))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        public bool HasExpired(long nowMs)
        {
            return _dicts.Count > 0 && nowMs >= _deadlineMs;
        }

        /// <summary>Requested dictionaries that never reported loaded by the deadline.</summary>
        public IEnumerable<string> GetUnloadedDicts()
        {
            for (int i = 0; i < _dicts.Count; i++)
            {
                if (!_loaded.Contains(_dicts[i]))
                {
                    yield return _dicts[i];
                }
            }
        }
    }
}
