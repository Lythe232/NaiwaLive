using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace NaiwaDesktop
{
    internal sealed class DesktopPreferences
    {
        internal const int FavoriteLimit = 3;
        private static readonly int Looks = Enum.GetValues(typeof(Appearance)).Length;
        private readonly string file;
        // Every form owns its hat, glasses and collar. Indexed by Appearance so
        // switching forms neither borrows nor clears the clothes of another form.
        private readonly Outfit[] worn = new Outfit[Looks];
        // Saved looks belong to one form as well, in menu order.
        private readonly List<Outfit>[] favorites;
        internal Point? Location;
        // Old profiles recorded the top of a 305-unit window. Keep the
        // keyboard at the same screen position when adding room for hats.
        internal int LocationHeight = 305;
        internal double Scale = 1;
        internal bool Pin = true;
        internal bool FollowGaze = true;
        internal bool LaughWithSound = true;
        internal Appearance Appearance;

        // The outfit of the form the user is looking at.
        internal Outfit Outfit
        {
            get { return worn[(int)Appearance]; }
            set { worn[(int)Appearance] = value; }
        }

        internal Outfit OutfitFor(Appearance look) { return worn[(int)look]; }

        // A form that was never dressed stays bare, even when another form wears
        // a full set. Reading through the index keeps that rule in one place.
        internal bool HasOutfit(Appearance look)
        {
            return !worn[(int)look].Empty;
        }

        internal List<Outfit> Favorites(Appearance look)
        {
            return favorites[(int)look];
        }

        // An empty look is never saved, the same look is stored once, and a full
        // list refuses the new one instead of dropping an older choice.
        internal bool AddFavorite(Appearance look, Outfit outfit)
        {
            List<Outfit> saved = favorites[(int)look];
            if (outfit.Empty || saved.Count >= FavoriteLimit) return false;
            for (int i = 0; i < saved.Count; i++)
                if (saved[i].Matches(outfit)) return false;
            saved.Add(outfit);
            return true;
        }

        internal bool RemoveFavorite(Appearance look, int index)
        {
            List<Outfit> saved = favorites[(int)look];
            if (index < 0 || index >= saved.Count) return false;
            saved.RemoveAt(index);
            return true;
        }

        internal DesktopPreferences(string folder)
        {
            file = Path.Combine(folder, "settings.ini");
            favorites = new List<Outfit>[Looks];
            for (int i = 0; i < Looks; i++) favorites[i] = new List<Outfit>();
            try
            {
                if (File.Exists(file)) ReadIni();
                else ImportXml(Path.Combine(folder, "settings.xml"));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (XmlException) { }
        }

        private void ReadIni()
        {
            var values = File.ReadLines(file).Select(line => line.Split(new[] { '=' }, 2))
                .Where(pair => pair.Length == 2);
            string location = null;
            bool oldSanta = false, oldSleep = false;
            Headwear hat = Headwear.None;
            NeckAccessory neck = NeckAccessory.None;
            bool glasses = false;
            var records = new List<string[]>();
            foreach (string[] pair in values)
            {
                switch (pair[0])
                {
                    case "location": location = pair[1]; break;
                    case "locationHeight":
                        int height;
                        if (int.TryParse(pair[1], out height) && height > 0 && height <= TypingDesk.BaseHeight)
                            LocationHeight = height;
                        break;
                    case "scale": SetScale(pair[1]); break;
                    case "pin": Pin = ReadBool(pair[1], Pin); break;
                    case "followGaze": FollowGaze = ReadBool(pair[1], FollowGaze); break;
                    case "laughSound": LaughWithSound = ReadBool(pair[1], LaughWithSound); break;
                    case "santaCap": oldSanta = ReadBool(pair[1], false); break;
                    case "sleepCap": oldSleep = ReadBool(pair[1], false); break;
                    case "hat":
                        Headwear storedHat;
                        if (TryValue(pair[1], out storedHat)) hat = storedHat;
                        break;
                    case "roundGlasses": glasses = ReadBool(pair[1], glasses); break;
                    case "appearance":
                        Appearance appearance;
                        if (TryValue(pair[1], out appearance)) Appearance = appearance;
                        break;
                    case "neck":
                        NeckAccessory storedNeck;
                        if (TryValue(pair[1], out storedNeck)) neck = storedNeck;
                        break;
                    default:
                        if (pair[0].StartsWith("favorite.", StringComparison.Ordinal)) ReadFavorite(pair[0], pair[1]);
                        else if (pair[0].StartsWith("outfit.", StringComparison.Ordinal)) records.Add(pair);
                        break;
                }
            }
            for (int i = 0; i < Looks; i++) TrimFavorites(favorites[i]);
            // A profile written before the wardrobe became per-form keeps its
            // single outfit on the form that was selected at the time. The other
            // forms stay bare until the user dresses them.
            var legacy = new Outfit { Hat = hat, Neck = neck, RoundGlasses = glasses };
            if (legacy.Hat == Headwear.None)
                legacy.Hat = oldSanta ? Headwear.Santa : oldSleep ? Headwear.Sleep : Headwear.None;
            worn[(int)Appearance] = legacy;
            // Apply only valid fields over the active form's legacy record.
            // A stored None or False explicitly removes that part.
            foreach (string[] pair in records)
            {
                string[] parts = pair[0].Split('.');
                Appearance look;
                if (parts.Length == 3 && TryValue(parts[1], out look))
                    ApplyField(ref worn[(int)look], parts[2], pair[1]);
            }
            if (location != null)
            {
                string[] position = location.Split(',');
                if (position.Length == 2) SetLocation(position[0], position[1]);
            }
        }

        // These enums are single choices. Enum.TryParse also accepts comma-
        // separated flags, which can otherwise select a completely different hat.
        private static bool TryValue<T>(string value, out T result) where T : struct
        {
            result = default(T);
            return value.IndexOf(',') < 0 && Enum.TryParse(value, out result) &&
                Enum.IsDefined(typeof(T), result);
        }

        private static bool ApplyField(ref Outfit outfit, string field, string value)
        {
            switch (field)
            {
                case "hat":
                    Headwear hat;
                    if (!TryValue(value, out hat)) return false;
                    outfit.Hat = hat;
                    return true;
                case "neck":
                    NeckAccessory neck;
                    if (!TryValue(value, out neck)) return false;
                    outfit.Neck = neck;
                    return true;
                case "glasses":
                    bool glasses;
                    if (!bool.TryParse(value, out glasses)) return false;
                    outfit.RoundGlasses = glasses;
                    return true;
                default: return false;
            }
        }

        private void ReadFavorite(string key, string value)
        {
            string[] parts = key.Split('.');
            Appearance look;
            int index;
            if (parts.Length != 4 || !TryValue(parts[1], out look) ||
                !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out index) ||
                index < 0 || index >= FavoriteLimit) return;
            List<Outfit> saved = favorites[(int)look];
            Outfit outfit = index < saved.Count ? saved[index] : new Outfit();
            if (!ApplyField(ref outfit, parts[3], value)) return;
            while (saved.Count <= index) saved.Add(new Outfit());
            saved[index] = outfit;
        }

        // A hand-edited profile can hold gaps, repeats or too many looks. Keep
        // the list loadable and in the order the menu expects.
        private static void TrimFavorites(List<Outfit> saved)
        {
            saved.RemoveAll(IsEmpty);
            for (int i = saved.Count - 1; i >= 0; i--)
                for (int j = 0; j < i; j++)
                    if (saved[j].Matches(saved[i])) { saved.RemoveAt(i); break; }
            while (saved.Count > FavoriteLimit) saved.RemoveAt(saved.Count - 1);
        }

        private static bool IsEmpty(Outfit outfit) { return outfit.Empty; }

        private void ImportXml(string previous)
        {
            if (!File.Exists(previous)) return;
            var xml = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(previous, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
                xml.Load(reader);
            XmlElement root = xml.DocumentElement;
            if (root == null) return;
            Func<string, string> value = name => root[name] == null ? null : root[name].InnerText;
            if (ReadBool(value("HasPosition"), false)) SetLocation(value("X"), value("Y"));
            SetScale(value("Scale"));
            Pin = ReadBool(value("AlwaysOnTop"), Pin);
        }

        private void SetLocation(string left, string top)
        {
            int x, y;
            if (int.TryParse(left, NumberStyles.Integer, CultureInfo.InvariantCulture, out x) &&
                int.TryParse(top, NumberStyles.Integer, CultureInfo.InvariantCulture, out y)) Location = new Point(x, y);
        }

        private void SetScale(string value)
        {
            double scale;
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out scale) &&
                (scale == .75 || scale == 1 || scale == 1.3)) Scale = scale;
        }

        private static bool ReadBool(string value, bool fallback)
        {
            bool flag;
            return bool.TryParse(value, out flag) ? flag : fallback;
        }

        // Capture values on the dispatcher before queuing disk IO. The worker
        // never reads outfit or position fields that the user can still change.
        internal Action PrepareSave()
        {
            string position = Location.HasValue ? string.Format(CultureInfo.InvariantCulture, "{0},{1}", Location.Value.X, Location.Value.Y) : "";
            var snapshot = (Outfit[])worn.Clone();
            var stored = new Outfit[Looks][];
            for (int i = 0; i < Looks; i++) stored[i] = favorites[i].ToArray();
            var lines = new List<string>
            {
                "location=" + position, "locationHeight=" + LocationHeight,
                "scale=" + Scale.ToString(CultureInfo.InvariantCulture), "pin=" + Pin,
                "followGaze=" + FollowGaze, "laughSound=" + LaughWithSound,
                // The flat keys still describe the selected form so a 0.1.1
                // build can read this profile without the per-form records.
                "hat=" + snapshot[(int)Appearance].Hat, "roundGlasses=" + snapshot[(int)Appearance].RoundGlasses,
                "neck=" + snapshot[(int)Appearance].Neck, "appearance=" + Appearance
            };
            for (int i = 0; i < snapshot.Length; i++)
            {
                string look = ((Appearance)i).ToString();
                lines.Add("outfit." + look + ".hat=" + snapshot[i].Hat);
                lines.Add("outfit." + look + ".neck=" + snapshot[i].Neck);
                lines.Add("outfit." + look + ".glasses=" + snapshot[i].RoundGlasses);
            }
            for (int i = 0; i < stored.Length; i++)
            {
                for (int j = 0; j < stored[i].Length; j++)
                {
                    string prefix = "favorite." + ((Appearance)i) + "." + j + ".";
                    lines.Add(prefix + "hat=" + stored[i][j].Hat);
                    lines.Add(prefix + "neck=" + stored[i][j].Neck);
                    lines.Add(prefix + "glasses=" + stored[i][j].RoundGlasses);
                }
            }
            string[] content = lines.ToArray();
            return delegate
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string pending = file + ".pending";
                File.WriteAllLines(pending, content);
                if (File.Exists(file)) File.Replace(pending, file, null);
                else File.Move(pending, file);
            };
        }
    }
}
