using System.Speech.Synthesis;

namespace BarakTracker;

public static class Voix
{
    public static bool Muet;
    static SpeechSynthesizer synth;
    static readonly object v = new();

    public static void Dire(string texte)
    {
        if (string.IsNullOrWhiteSpace(texte)) return;
        Journal.Ecrire((Muet || !Program.Cfg.Voix ? "voix (coupée, pas dit) : " : "voix : ") + texte);
        if (Muet || !Program.Cfg.Voix) return;
        Task.Run(() =>
        {
            try
            {
                lock (v)
                {
                    if (synth == null)
                    {
                        synth = new SpeechSynthesizer();
                        var fr = synth.GetInstalledVoices().FirstOrDefault(x => x.Enabled && x.VoiceInfo.Culture.TwoLetterISOLanguageName == "fr");
                        if (fr != null) synth.SelectVoice(fr.VoiceInfo.Name);
                        synth.Rate = 1;
                    }
                    synth.SpeakAsyncCancelAll();
                    synth.SpeakAsync(texte);
                }
            }
            catch { }
        });
    }

    /// <summary>Contrôle sans bruit : fabrique la phrase dans la mémoire et dit quelle voix est utilisée.</summary>
    public static string Essai()
    {
        using var s = new SpeechSynthesizer();
        var fr = s.GetInstalledVoices().FirstOrDefault(x => x.Enabled && x.VoiceInfo.Culture.TwoLetterISOLanguageName == "fr");
        if (fr != null) s.SelectVoice(fr.VoiceInfo.Name);
        using var ms = new MemoryStream();
        s.SetOutputToWaveStream(ms);
        s.Speak("Près de Dortoirs. Carrefour, 240 mètres, devant à droite.");
        return "voix=" + (fr != null ? fr.VoiceInfo.Name : "aucune voix française") + " ; octets=" + ms.Length;
    }

    public static void Bip()
    {
        if (Muet || !Program.Cfg.Bip) return;
        Task.Run(() => { try { Console.Beep(1100, 90); Console.Beep(1500, 110); } catch { } });
    }
}
