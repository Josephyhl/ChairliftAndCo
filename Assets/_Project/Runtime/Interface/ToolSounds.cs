using System;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Construction;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// What is heard of the work with the three building tools (14.6): a note for every point that is set, and in the end what stands, has grown
    /// or is gone. It listens to the tools, so it is the same whether a key, a button or a click on the mountain was used.
    /// </summary>
    public sealed class ToolSounds : IDisposable
    {
        readonly LiftPlacementTool _lifts;
        readonly TrailDrawingTool _trails;
        readonly FacilityPlacementTool _buildings;
        readonly VisualElement _root;
        TrailDraft _draft;
        double _width;
        int _points;

        public ToolSounds(UiContext ui, VisualElement root)
        {
            (_lifts, _trails, _buildings, _root) = (ui.Lifts, ui.Trails, ui.Buildings, root);
            _lifts.ProposalChanged += Drawn;
            _lifts.PresetChanged += Turned;
            _lifts.LiftBuilt += Built;
            _lifts.LiftRemoved += Gone;
            _lifts.Refused += Refused;
            _trails.DraftChanged += Drawn;
            _trails.TrailBuilt += Built;
            _trails.TrailRemoved += Gone;
            _trails.Refused += Refused;
            _buildings.DraftChanged += Turned;
            _buildings.FacilityBuilt += Built;
            _buildings.FacilityEnlarged += Enlarged;
            _buildings.FacilitySold += Sold;
            _buildings.Refused += Refused;
        }

        public void Dispose()
        {
            if (_lifts != null)
            {
                _lifts.ProposalChanged -= Drawn;
                _lifts.PresetChanged -= Turned;
                _lifts.LiftBuilt -= Built;
                _lifts.LiftRemoved -= Gone;
                _lifts.Refused -= Refused;
            }

            if (_trails != null)
            {
                _trails.DraftChanged -= Drawn;
                _trails.TrailBuilt -= Built;
                _trails.TrailRemoved -= Gone;
                _trails.Refused -= Refused;
            }

            if (_buildings == null) return;
            _buildings.DraftChanged -= Turned;
            _buildings.FacilityBuilt -= Built;
            _buildings.FacilityEnlarged -= Enlarged;
            _buildings.FacilitySold -= Sold;
            _buildings.Refused -= Refused;
        }

        /// <summary>The second station answers the first a fifth higher.</summary>
        void Drawn(LiftPlacementTool tool)
        {
            int stations = tool.Proposal?.Count ?? 0;
            Points(stations, stations > 1 ? 4 : 1);
        }

        void Drawn(TrailDrawingTool tool)
        {
            var draft = tool.Draft;
            double width = draft?.WidthMeters ?? 0.0;
            if (ReferenceEquals(draft, _draft) && width != _width) _root.Sound(Cue.Turn);
            (_draft, _width) = (draft, width);
            int points = draft?.Count ?? 0;
            Points(points, points);
        }

        void Points(int count, int note)
        {
            if (count > _points) _root.Sound(Cue.Point, note);
            else if (count < _points) _root.Sound(Cue.Undo);
            _points = count;
        }

        void Turned(LiftPlacementTool tool) => _root.Sound(Cue.Turn);
        void Turned(FacilityPlacementTool tool) => _root.Sound(Cue.Turn);
        void Built(LiftPlacementTool tool, BuiltLift lift) => _root.Sound(Cue.BuildLift);
        void Built(TrailDrawingTool tool, BuiltTrail trail) => _root.Sound(Cue.BuildTrail);
        void Built(FacilityPlacementTool tool, FacilitySite site) => _root.Sound(Cue.BuildBuilding);
        void Enlarged(FacilityPlacementTool tool, FacilitySite site) => _root.Sound(Cue.Upgrade);
        void Sold(FacilityPlacementTool tool, FacilitySite site) => _root.Sound(Cue.Money);
        void Gone(LiftPlacementTool tool, BuiltLift lift) => _root.Sound(Cue.Remove);
        void Gone(TrailDrawingTool tool, BuiltTrail trail) => _root.Sound(Cue.Remove);
        void Refused(LiftPlacementTool tool) => _root.Sound(Cue.Denied);
        void Refused(TrailDrawingTool tool) => _root.Sound(Cue.Denied);
        void Refused(FacilityPlacementTool tool) => _root.Sound(Cue.Denied);
    }
}
