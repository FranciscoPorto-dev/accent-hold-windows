using System.Collections.Generic;
using System.Windows.Forms;

namespace AccentHold
{
    // One instance per keyboard hook. No timers, windows or synthetic input here.
    internal sealed class Picker
    {
        private static readonly Dictionary<char, string> Accents = new Dictionary<char, string>
        {
            { 'a', "àáâäæãåā" }, { 'e', "èéêëēėę" }, { 'i', "îïíīįì" },
            { 'o', "ôöòóœøōõ" }, { 'u', "ûüùúū" }, { 'c', "çćč" },
            { 'n', "ñń" }, { 's', "ßśš" }, { 'y', "ÿ" }, { 'z', "žźż" }, { 'l', "ł" }
        };

        // Let the first letter down and its matching up through. Only suppress repeats.
        private readonly HashSet<Keys> letters = new HashSet<Keys>();
        private readonly HashSet<Keys> consumed = new HashSet<Keys>();
        private Keys pending;
        private string choices;
        private uint started;
        private readonly uint delay;

        public bool Active { get { return choices != null; } }
        public bool Halfway(uint now)
        {
            return pending != Keys.None && unchecked(now - started) >= delay / 2;
        }
        public string Options { get { return pending == Keys.None ? choices : null; } }
        public int Selection { get; private set; }

        public Picker(uint delayMs)
        {
            delay = delayMs;
            Cancel();
        }

        public void Cancel()
        {
            choices = null;
            pending = Keys.None;
            Selection = -1;
        }

        public void Reset()
        {
            Cancel();
            letters.Clear();
            consumed.Clear();
        }

        public bool Release(Keys key)
        {
            if (pending == key) Cancel();
            letters.Remove(key);
            return consumed.Remove(key);
        }

        public void Tick(uint now)
        {
            if (pending != Keys.None && unchecked(now - started) >= delay)
                pending = Keys.None;
        }

        public char Choose(int index)
        {
            if (Options == null || index < 0 || index >= choices.Length) return '\0';
            char result = choices[index];
            Cancel();
            return result;
        }

        private static bool Navigation(Keys key)
        {
            return key == Keys.Left || key == Keys.Right || key == Keys.Tab;
        }

        // Returns whether Windows should swallow this down event. "letter" is
        // translated by the foreground layout, or zero for a non-letter key.
        public bool Press(Keys key, char letter, bool shift, uint now, out char result)
        {
            result = '\0';
            if (letters.Contains(key)) return true;
            if (consumed.Contains(key) && !(Navigation(key) && Options != null)) return true;
            if (key == Keys.LShiftKey || key == Keys.RShiftKey || key == Keys.ShiftKey) return false;

            if (Options != null)
            {
                int index = -1;
                if (key >= Keys.D1 && key <= Keys.D9) index = key - Keys.D1;
                if (key >= Keys.NumPad1 && key <= Keys.NumPad9) index = key - Keys.NumPad1;
                if (index >= 0)
                    result = Choose(index);
                else if (Navigation(key))
                {
                    bool reverse = key == Keys.Left || (key == Keys.Tab && shift);
                    int n = choices.Length;
                    Selection = Selection < 0 ? (reverse ? n - 1 : 0)
                        : (Selection + (reverse ? -1 : 1) + n) % n;
                }
                else if (key == Keys.Enter && Selection >= 0)
                    result = Choose(Selection);
                else if (key == Keys.Escape)
                    Cancel();
                else
                    return Begin(key, letter, now);

                consumed.Add(key);
                return true;
            }
            return Begin(key, letter, now);
        }

        private bool Begin(Keys key, char letter, uint now)
        {
            Cancel();
            string options;
            if (Accents.TryGetValue(char.ToLowerInvariant(letter), out options))
            {
                letters.Add(key);
                pending = key;
                started = now;
                choices = char.IsUpper(letter) ? options.ToUpperInvariant() : options;
            }
            return false;
        }
    }
}
