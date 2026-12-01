using System.Collections.Generic;
using UnityEngine;

namespace Inosense.Movement
{
    public class MovementSet : MonoBehaviour
    {
        private MovementEntry[] _entries;

        public MovementEntry[] Entries => _entries;

        private void Awake() => BuildEntryCache();

        private void BuildEntryCache()
        {
            var list = new List<MovementEntry>();
            for (int i = 0; i < transform.childCount; i++)
            {
                var entry = transform.GetChild(i).GetComponent<MovementEntry>();
                if (entry != null) list.Add(entry);
            }
            _entries = list.ToArray();
        }

#if UNITY_EDITOR
        public void RebuildEntriesForTest() => BuildEntryCache();
#endif
    }
}
