using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using static GrabbySlappy.Changelog;
using static GrabbySlappy.Look;

namespace GrabbySlappy;

/// <summary>Shows searchable release notes in the plugin, opening once per update after the introduction.</summary>
internal sealed class ChangelogWindow : ZoomWindow {
    private static readonly Vector4 CreditColour = Vector4.Lerp(Soft, Violet, 0.6f);
    private readonly Settings config;
    private readonly Action save;
    private string search = string.Empty;
    private string? contributor;
    private bool scrollTop;

    internal ChangelogWindow(Settings config, Action save)
        : base("Slappy & Grabby - Changelog###GrabbySlappyChangelog", whole: true) {
        this.config = config;
        this.save = save;
        Size = new Vector2(640, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(360, 240), MaximumSize = new Vector2(4000, 4000) };
        IsOpen = config.IntroSeen && Unread;
    }

    private bool Unread => PluginInfo.BuildVersion == Releases[0].Version && config.LastSeenChangelogVersion != PluginInfo.BuildVersion;

    public override void OnOpen() {
        search = string.Empty;
        contributor = null;
        scrollTop = true;
        // The game's hidden UI can postpone the first drawing until well after load.
        if(!Unread) return;
        config.LastSeenChangelogVersion = PluginInfo.BuildVersion;
        save();
    }

    protected override void DrawBody() {
        ImGui.SetNextItemWidth(-1);
        if(ImGui.InputTextWithHint("##find", "Search by version, contributor or keyword", ref search, 100)) scrollTop = true;
        bool? expand = null;
        if(ImGui.SmallButton("Collapse all")) expand = false;
        ImGui.SameLine();
        if(ImGui.SmallButton("Expand all")) expand = true;
        if(contributor != null) {
            ImGui.TextColored(CreditColour, contributor);
            ImGui.SameLine();
            if(ImGui.SmallButton("Clear filter")) ToggleContributor(contributor);
        }
        var visible = ImGui.BeginChild("##releases", Vector2.Zero, false);
        try {
            if(!visible) return;
            var filtered = search.Length != 0 || contributor != null;
            if(filtered && scrollTop) expand ??= true;
            if(scrollTop || expand != null) { ImGui.SetScrollY(0); scrollTop = false; }
            // Keep the full list's open sections intact while exploring search results.
            ImGui.PushID(filtered ? 1 : 0);
            DpsHeaderStyle(true);
            try { DrawReleases(expand); }
            finally { DpsHeaderStyle(false); ImGui.PopID(); }
        } finally { ImGui.EndChild(); }
    }

    private void DrawReleases(bool? expand) {
        var adult = AdultOptions.AdultShown(config);
        // Apply a click to the whole list next frame, including the notes above it.
        var filter = contributor;
        var any = false;
        foreach(var release in Releases) {
            var matchVersion = release.Version.Contains(search, StringComparison.OrdinalIgnoreCase);
            Kind? previous = null;
            foreach(var note in release.Notes) {
                if(!note.Matches(adult, matchVersion ? string.Empty : search, filter)) continue;
                // Delay both headings so a hidden or filtered group leaves no trace.
                if(previous == null) {
                    if(any) ImGui.Dummy(new Vector2(0, 12 * Scale));
                    any = true;
                    if(expand is bool open) ImGui.SetNextItemOpen(open, ImGuiCond.Always);
                    if(!ImGui.CollapsingHeader(release.Title, ImGuiTreeNodeFlags.DefaultOpen)) break;
                }
                if(previous != note.Category) {
                    ImGui.Spacing();
                    switch(note.Category) {
                        case Kind.New: ImGui.TextColored(Teal, "New features"); break;
                        case Kind.Improved: ImGui.TextColored(Sky, "Improvements"); break;
                        case Kind.Fixed: ImGui.TextColored(Amber, "Fixes"); break;
                    }
                    previous = note.Category;
                }
                DrawNote(note);
            }
        }
        if(!any) ImGui.TextColored(Muted, "No matching release notes.");
    }

    private void ToggleContributor(string tag) {
        contributor = contributor == tag ? null : tag;
        scrollTop = true;
    }

    private void DrawNote(Note note) {
        ImGui.Bullet();
        var indent = ImGui.GetCursorPosX();
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        ImGui.TextWrapped(note.Text);
        foreach(var tag in note.Credits) {
            // SameLine after wrapped text starts beside the first line, so move the credit below it.
            if(ImGui.GetItemRectSize().Y <= ImGui.GetTextLineHeight()
                && ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + ImGui.CalcTextSize(tag).X <= right)
                ImGui.SameLine();
            else ImGui.SetCursorPosX(indent);
            ImGui.TextColored(CreditColour, tag);
            if(!ImGui.IsItemHovered()) continue;
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if(ImGui.IsItemClicked()) ToggleContributor(tag);
            PluginTip.Text(contributor == tag ? "Click to clear the contributor filter" : "Click to filter by contributor");
        }
    }
}
