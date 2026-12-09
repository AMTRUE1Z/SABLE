using System.Speech.Synthesis;
using SableSetup.Models;

namespace SableSetup.Services;

sealed class VoiceSpeaker : IDisposable
{
    readonly SpeechSynthesizer _synth = new();
    bool _ready;

    public VoiceSpeaker()
    {
        try
        {
            var voice = _synth.GetInstalledVoices()
                .FirstOrDefault(item => item.Enabled && item.VoiceInfo.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                ?? _synth.GetInstalledVoices().FirstOrDefault(item => item.Enabled);
            if (voice == null)
                return;
            _synth.SelectVoice(voice.VoiceInfo.Name);
            _ready = true;
        }
        catch (Exception ex)
        {
            SetupStore.Log("speech: " + ex.Message);
        }
    }

    public bool SpeakTier(ChatterboxTier tier, string line)
    {
        if (!_ready)
            return false;
        try
        {
            _synth.SpeakAsyncCancelAll();
            _synth.Rate = tier switch
            {
                ChatterboxTier.Nano => 2,
                ChatterboxTier.Original => -1,
                _ => 0
            };
            _synth.SpeakAsync(line);
            return true;
        }
        catch (Exception ex)
        {
            SetupStore.Log("speech: " + ex.Message);
            return false;
        }
    }

    public void Dispose()
    {
        try { _synth.SpeakAsyncCancelAll(); } catch { /* shutting down */ }
        _synth.Dispose();
    }
}
