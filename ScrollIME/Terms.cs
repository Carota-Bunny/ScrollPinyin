using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ScrollLab {
    // Only take over a known identifier at the boundary between letters and a
    // digit, hyphen, slash or equals sign. No document text is inspected.
    internal static class Terms {
        static readonly Dictionary<string,string> Heads=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"ph","pH"},{"gaussian","Gaussian"},{"pbe","PBE"},{"dft","DFT"},{"b","B"},{"cp","CP"},
            {"co","CO"},{"h","H"},{"d","D"},{"n","N"},{"o","O"},{"tio","TiO"},
            {"sio","SiO"},{"fe","Fe"},{"ch","CH"},{"na","Na"},{"nh","NH"},{"no","NO"},
            {"c","C"},{"so","SO"},{"po","PO"},{"ni","Ni"},{"v","V"},{"hno","HNO"},
            {"k","K"},{"hcl","HCl"},{"naoh","NaOH"},{"ft","FT"},
            {"uv","UV"},{"lammps","LAMMPS"},{"gromacs","GROMACS"},{"orca","ORCA"}
        };
        // Public examples only. Entries matched by a letter prefix can use mixed case.
        static readonly string[] Literal={"FT-IR","UV-Vis","DFT-D3","PBE0-D3","B3LYP","CP2K",
            "H2O","D2O","H2O2","CH4","CO2","CO32-",
            "Na2CO3","NaHCO3","Fe3+","Fe2+","NH4+","NO3-","SO42-","PO43-","SiO2","TiO2","HNO3","N2","O2"};
        static readonly Dictionary<string,string> Chemistry=new Dictionary<string,string>{
            {"CO32-","CO₃²⁻"},{"Na2CO3","Na₂CO₃"},{"NaHCO3","NaHCO₃"},{"Fe2+","Fe²⁺"},{"Fe3+","Fe³⁺"},
            {"NH4+","NH₄⁺"},{"NO3-","NO₃⁻"},{"SO42-","SO₄²⁻"},{"PO43-","PO₄³⁻"},
            {"H2O","H₂O"},{"D2O","D₂O"},{"H2O2","H₂O₂"},{"CH4","CH₄"},{"CO2","CO₂"},
            {"SiO2","SiO₂"},{"TiO2","TiO₂"},{"HNO3","HNO₃"},{"N2","N₂"},{"O2","O₂"}
        };
        static readonly Regex Measured=new Regex(@"^(?:pH=?[0-9]{0,2}(?:\.[0-9]{0,5})?|Gaussian[0-9]{1,3}|(?:C|N|O|V|PBE|ORCA|GROMACS|LAMMPS)[0-9]{1,4}(?:\.[0-9]{0,3})?)$",RegexOptions.CultureInvariant);
        public static bool Start(string head,char next){
            if(head.Length==0||head.Length>12)return false;
            if(!((next>='0'&&next<='9')||next=='-'||next=='/'||next=='='||next=='+'))return false;
            // Keep single lowercase abbreviations and common pinyin (ni, na, ao, ...) selectable.
            if(head==head.ToLowerInvariant() &&
               !Regex.IsMatch(head,@"^(ph|gaussian|dft|pbe|co|tio|sio|hno|orca|gromacs|lammps|ft|cp)$"))return false;
            return Valid(head+next);
        }
        static string Normalize(string s) {
            int i=0;while(i<s.Length&&((s[i]>='A'&&s[i]<='Z')||(s[i]>='a'&&s[i]<='z')))i++;
            string word;
            if(!Heads.TryGetValue(s.Substring(0,i),out word))return s;
            return word+s.Substring(i);
        }
        static string LiteralFor(string s,bool exact){
            foreach(var word in Literal)if(exact?String.Equals(word,s,StringComparison.OrdinalIgnoreCase):
                word.StartsWith(s,StringComparison.OrdinalIgnoreCase))return word;
            return null;
        }
        public static bool Valid(string value){
            if(value.Length==0||value.Length>32)return false;
            string code=Normalize(value);
            return Measured.IsMatch(code)||LiteralFor(code,false)!=null;
        }
        public static string Display(string s) {
            string code=Normalize(s);
            string word=LiteralFor(code,true);
            if(word!=null){
                string chem;
                return Chemistry.TryGetValue(word,out chem)?chem:word;
            }
            if(Regex.IsMatch(code,@"^pH[0-9]"))return "pH "+code.Substring(2);
            if(code.StartsWith("pH="))return "pH = "+code.Substring(3);
            if(Regex.IsMatch(code,@"^Gaussian[0-9]"))return "Gaussian "+code.Substring(8);
            return code;
        }
    }
}
