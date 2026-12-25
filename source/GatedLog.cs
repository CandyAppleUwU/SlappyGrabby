using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using Dalamud.Plugin.Services;

namespace GrabbySlappy;

// Warning, Information, Debug: dev detail, in the Dalamud log and the support log (SupportLog.cs) only with the dev
// switch on (the dev window, or /slappy debug). Always in the support log: Event, Act, errors and exceptions.
public sealed class GatedLog {
    private readonly Func<IPluginLog> raw;
    public GatedLog(Func<IPluginLog> raw) => this.raw = raw;

    public void Warning(string text) { if(!Plugin.LoggingOn) return; SupportLog.Write(SupportLog.Tier.Debug, text); raw().Warning(text); }
    public void Warning(Exception ex, string text) { SupportLog.Write(SupportLog.Tier.Warn, text, ex); raw().Warning(ex, text); }
    public void Information(string text) { if(!Plugin.LoggingOn) return; SupportLog.Write(SupportLog.Tier.Debug, text); raw().Information(text); }
    public void Debug(string text) { if(!Plugin.LoggingOn) return; SupportLog.Write(SupportLog.Tier.Debug, text); raw().Debug(text); }
    public void Error(string text) { SupportLog.Write(SupportLog.Tier.Error, text); raw().Error(text); }
    public void Error(Exception ex, string text) { SupportLog.Write(SupportLog.Tier.Error, text, ex); raw().Error(ex, text); }
    // something that happened, worth a line in every support log
    public void Event(string text) { SupportLog.Write(SupportLog.Tier.Debug, text); if(Plugin.LoggingOn) raw().Warning(text); }
    // a failure that can come every frame: in the support log once a session
    public void EventOnce(string text) { SupportLog.WriteOnce(SupportLog.Tier.Debug, text); if(Plugin.LoggingOn) raw().Warning(text); }
    // something done: who did what to whom - "[module] text" in the Dalamud log with the switch on
    public void Act(string module, string text) { var line = $"[{module}] {text}"; SupportLog.Write(SupportLog.Tier.Info, line); if(Plugin.LoggingOn) raw().Information(line); }
    // a measurement for a test: the support log only, only with the switch on; the $"..." isn't even built with it off
    public void Trace(string module, ref TraceText text) { if(Plugin.LoggingOn) SupportLog.Write(SupportLog.Tier.Trace, $"[{module}] {text.Text()}"); }
    public void Trace(string module, string text) { if(Plugin.LoggingOn) SupportLog.Write(SupportLog.Tier.Trace, $"[{module}] {text}"); }
}

[InterpolatedStringHandler]
public ref struct TraceText {
    private DefaultInterpolatedStringHandler inner;
    public TraceText(int literalLength, int formattedCount, out bool on) {
        on = Plugin.LoggingOn;
        inner = on ? new DefaultInterpolatedStringHandler(literalLength, formattedCount, CultureInfo.InvariantCulture) : default;
    }
    public void AppendLiteral(string value) => inner.AppendLiteral(value);
    public void AppendFormatted<T>(T value) => inner.AppendFormatted(value);
    public void AppendFormatted<T>(T value, string? format) => inner.AppendFormatted(value, format);
    public void AppendFormatted<T>(T value, int alignment) => inner.AppendFormatted(value, alignment);
    public void AppendFormatted<T>(T value, int alignment, string? format) => inner.AppendFormatted(value, alignment, format);
    public void AppendFormatted(ReadOnlySpan<char> value) => inner.AppendFormatted(value);
    public void AppendFormatted(string? value) => inner.AppendFormatted(value);
    internal string Text() => inner.ToStringAndClear();
}
