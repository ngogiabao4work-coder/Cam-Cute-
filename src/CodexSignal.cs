using System;
using System.Security.Cryptography;
using System.Text;

namespace CamWidget {
internal enum CodexEvent { Started=1, Permission, Replied, Interrupted }

internal static class CodexSignal {
    internal const int Message=0x8000+317;
    internal static readonly IntPtr MessageOnly=new IntPtr(-3);
    internal const string Switch="--cam-codex-hook";

    // Both binaries live in the same directory. A separate build cannot notify the live pet.
    internal static string WindowName(string directory){
        return "Cam.Codex."+Key(directory.TrimEnd('\\','/').ToUpperInvariant()).ToString("X16");
    }

    internal static long Key(string value){
        using(var sha=SHA256.Create()){
            return BitConverter.ToInt64(sha.ComputeHash(Encoding.UTF8.GetBytes(value)),0);
        }
    }
}
}
