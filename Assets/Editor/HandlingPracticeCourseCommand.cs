using System;
using System.Collections.Generic;
using Presentation;
using UnityEditor;
using UnityEngine;

public static class HandlingPracticeCourseCommand
{
    private const string CourseName = "Handling Practice Circuit";

    [MenuItem("Tools/ReReVolt/Tracks/Create Handling Practice Circuit")]
    public static void CreateLocalDraft()
    {
        var store = new InGameTrackDraftStore();
        foreach (string id in store.ListLocalIds())
        {
            if (!store.TryLoad(id, out InGameTrackDraft existing, out _) || existing.Name != CourseName)
                continue;

            Debug.Log($"[HandlingPractice] {CourseName} is already in the local track library.");
            return;
        }

        InGameTrackDraft draft = BuildDraft();
        if (!store.TrySave(draft, out string error))
            throw new InvalidOperationException(error);

        Debug.Log($"[HandlingPractice] Saved {CourseName}. Select it in Local Race or the track editor.");
    }

    public static InGameTrackDraft BuildDraft()
    {
        InGameTrackDraft draft = InGameTrackDraft.Create(CourseName);

        // The start piece and seven long pieces give 128 m before the first turn.
        Add("straight-long", 7);
        Sweeper();
        Add("straight-short", 3);
        Add("corner-left-wide");
        Add("straight-long", 3);
        Add("s-bend-left");
        Add("s-bend-right");
        Add("straight-long", 2, TrackRoadSurface.Slick);
        Add("straight-long", 2);
        Add("straight-short");
        Sweeper();
        Add("straight-short", 3);
        Add("corner-left-wide");
        Add(InGameTrackKit.CloseId);

        IReadOnlyList<string> issues = InGameTrackRouteValidator.Validate(draft);
        if (issues.Count != 0)
            throw new InvalidOperationException(string.Join(System.Environment.NewLine, issues));
        return draft;

        void Sweeper()
        {
            Add("transition-left-45");
            Add("diagonal-long", 2);
            Add("transition-left-45");
        }

        void Add(string piece, int count = 1, TrackRoadSurface surface = TrackRoadSurface.Standard)
        {
            for (int i = 0; i < count; i++)
                if (!draft.Layout.TryAppend(piece, surface, out string error))
                    throw new InvalidOperationException($"Could not place {piece}: {error}");
        }
    }
}
