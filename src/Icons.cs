using System.Collections.Generic;
using System.Windows.Media;
using System.Linq;

namespace OrbitDeck;

// Original 24-unit line art. A shared stroke keeps preview and overlay identical.
static class Icons
{
    public static readonly Dictionary<string, Geometry> Paths = new Dictionary<string,string> {
        ["Map"] = "M2,5 L9,2 15,5 22,2 22,19 15,22 9,19 2,22 Z M9,2 V19 M15,5 V22",
        ["Bag"] = "M5,21 Q3,21 3,19 L4,9 Q4,5 8,5 H16 Q20,5 20,9 L21,19 Q21,21 19,21 Z M9,5 V3 Q12,1 15,3 V5 M7,21 V14 Q7,12 9,12 H15 Q17,12 17,14 V21 M10,8 H14 M14,12 V15",
        ["Group"] = "M14,8 A4,4 0 1 1 6,8 A4,4 0 1 1 14,8 M2,20 C2,12 18,12 18,20 M17,5 Q22,8 17,11 M19,15 Q22,16 22,19",
        ["Bolt"] = "M14,1 L4,14 H11 L10,23 21,9 H13 Z",
        ["Heart"] = "M12,21 L3,12 C-2,5 7,0 12,6 C17,0 26,5 21,12 Z M8,11 H10 L11,9 13,14 14,11 H16",
        ["Book"] = "M12,6 Q7,3 2,4 V19 Q7,18 12,21 Q17,18 22,19 V4 Q17,3 12,6 V21 M5,9 L9,10 M5,13 L9,14",
        ["Shield"] = "M12,2 L21,5 Q21,18 12,22 Q3,18 3,5 Z M12,6 V17",
        ["Horse"] = "M6,21 Q10,18 10,13 L5,15 2,12 8,5 7,2 12,4 Q21,4 21,21 Z M9,8 h0.4 M14,8 Q18,11 17,16",
        ["Flag"] = "M4,22 V4 C9,0 14,8 21,4 L19,10 21,15 C14,19 9,11 4,15",
        ["Target"] = "M20,12 A8,8 0 1 1 4,12 A8,8 0 1 1 20,12 M12,1 V7 M12,17 V23 M1,12 H7 M17,12 H23 M12,12 h0.2",
        ["Mic"] = "M9,5 A3,3 0 0 1 15,5 V11 A3,3 0 0 1 9,11 Z M5,10 Q5,18 12,18 Q19,18 19,10 M12,18 V22 M9,22 H15",
        ["Folder"] = "M2,19 V5 Q2,4 3,4 H9 L12,7 H21 Q22,7 22,9 V19 Q22,20 21,20 H3 Z M3,10 H21",
        ["Star"] = "M12,2 L15,9 22,9 17,14 18,21 12,17 6,21 7,14 2,9 9,9 Z",
        ["Sword"] = "M6,14 L17,3 22,2 21,7 10,18 Z M4,12 L12,20 M8,16 L3,21 M2,20 L4,22",
        ["Potion"] = "M8,2 H16 M10,2 V7 A8,8 0 1 0 14,7 V2 M5,14 Q9,11 13,14 Q16,16 19,14",
        ["Moon"] = "M20,16 A10,10 0 0 1 8,3 A10,10 0 1 0 20,16 Z M17,3 V9 M14,6 H20",
        ["Chat"] = "M3,4 H21 V17 H10 L5,21 V17 H3 Z M7,9 H17 M7,12 H13",
        ["Eye"] = "M1,12 Q12,-4 23,12 Q12,28 1,12 Z M16,12 A4,4 0 1 1 8,12 A4,4 0 1 1 16,12",
        ["Home"] = "M2,11 L12,2 22,11 M5,9 V21 H10 V14 H14 V21 H19 V9",
        ["Crown"] = "M3,6 L8,12 12,4 16,12 21,6 19,18 H5 Z M6,21 H18",
        ["Fire"] = "M11,2 Q18,7 16,12 L20,9 Q24,22 12,22 Q1,22 5,10 L8,13 Q12,10 11,2 Z",
        ["Camera"] = "M2,7 H7 L9,4 H15 L17,7 H22 V20 H2 Z M16,13 A4,4 0 1 1 8,13 A4,4 0 1 1 16,13",
        ["Music"] = "M9,17 V5 L21,2 V14 M9,17 A3.5,3 0 1 1 2,17 A3.5,3 0 1 1 9,17 M21,14 A3.5,3 0 1 1 14,14 A3.5,3 0 1 1 21,14",
        ["Keyboard"] = "M1,5 H23 V19 H1 Z M5,9 h1 M9,9 h1 M13,9 h1 M17,9 h1 M5,12 h1 M9,12 h1 M13,12 h1 M17,12 h1 M7,15 H17",
        ["Diamond"] = "M2,9 L7,3 H17 L22,9 12,22 Z M2,9 H22 M9,9 L12,3 15,9 12,22 Z"
    }.ToDictionary(pair => pair.Key, pair => Geometry.Parse(pair.Value));
}
