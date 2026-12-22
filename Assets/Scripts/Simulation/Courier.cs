using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Physical mounted messenger riding between Commander and target squad.
    /// Carries either an outgoing SquadOrder or an incoming SquadReport bundle, and can be intercepted.
    /// </summary>
    public class Courier
    {
        public int CourierId { get; }
        public Faction Faction { get; }
        public CourierType Type { get; set; }
        public int TargetSquadId { get; }
        public int SenderSquadId { get; set; }
        public SquadOrder OrderPayload { get; }
        public List<SquadReport> ReportPayload { get; set; }
        public string Headline { get; set; }

        public Vector2 Position { get; set; }
        public float HeadingDeg { get; set; }
        public readonly List<Vector2> Waypoints = new List<Vector2>();
        public bool IsFinished { get; set; }
        public bool WasIntercepted { get; set; }
        public float DispatchTime { get; }
        public float EstimatedArrivalTime { get; set; }
        public float NextRepathTime { get; set; }

        // Optional attached scene visual
        public GameObject VisualRoot;
        public SpriteRenderer IconRenderer;

        public Courier(int id, Faction faction, CourierType type, int targetSquadId, int senderSquadId,
            SquadOrder orderPayload, Vector2 startPos, float dispatchTime)
        {
            CourierId = id;
            Faction = faction;
            Type = type;
            TargetSquadId = targetSquadId;
            SenderSquadId = senderSquadId;
            OrderPayload = orderPayload;
            Position = startPos;
            DispatchTime = dispatchTime;
        }
    }
}
