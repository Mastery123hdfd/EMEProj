using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// Sends one army (the sender) to another army (the target) so the two merge.
    ///
    ///     SendToArmy.Send(sender, target);
    ///
    /// What happens:
    ///  - The meeting point is the target's NEXT STOP: the county it is heading for or feeding at on its route. If the
    ///    target has no route it stays where it is and that county is the meeting point.
    ///  - The sender is redirected at once onto a temporary one-stop Route to that county. The Route lives only inside
    ///    the order; it is never added to RouteHandler.
    ///  - The target is held (Army.Hold). If it is moving it still goes on to its next stop, but pauses there instead of
    ///    moving on; if it has no route it just stays put. Either way it takes no new routes until the order ends.
    ///  - Every frame ArmyHandler calls UpdateAll. As soon as the two armies' DetectionRadius circles touch (the distance
    ///    between them is at most the two radii added together), ArmyHandler.Merge folds the sender into the target.
    ///    That can happen before either army reaches the meeting point. Then the order ends and the target is released
    ///    (it carries on along its route, if it has one).
    ///
    /// Rules (a send that breaks one is refused with a warning):
    ///  - both armies are in ArmyHandler.ArmyPairs, alive, and on the same side;
    ///  - an army is either a sender or a target, not both: a target can't be sent anywhere until the armies sent to it
    ///    have arrived, and an army on its way to another one can't be chosen as a target. Several armies can be sent to
    ///    the same target. Sending an army that already has an order replaces its old order.
    ///
    /// The order ends early (the target is released, nothing merges) if either army is gone or has no living units,
    /// the sides stop matching, or the sender is given a different route. Armies are never merged by force: if the sender
    /// has more units than fit the target's capacity, the ones that fit move across and the rest stay in the sender
    /// (see ArmyHandler.Merge).
    /// </summary>
    public class SendToArmy
    {
        public readonly Army Sender;
        public readonly Army Target;
        /// <summary>The county where they meet: the target's next stop, or where it stands if it has no route.</summary>
        public readonly County Meeting;
        /// <summary>The sender's temporary route to the meeting county. It is not stored in RouteHandler.</summary>
        public readonly Route TempRoute;

        public bool Finished { get; private set; }

        static readonly List<SendToArmy> orders = new List<SendToArmy>();
        static readonly List<SendToArmy> scratch = new List<SendToArmy>();

        /// <summary>The orders in progress.</summary>
        public static IReadOnlyList<SendToArmy> Active { get { return orders; } }

        // Static data survives entering play mode when domain reload is switched off, so start every play clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            orders.Clear();
            scratch.Clear();
        }

        SendToArmy(Army sender, Army target, County meeting)
        {
            Sender = sender;
            Target = target;
            Meeting = meeting;
            TempRoute = new Route("To " + target.Name, new[] { meeting });
        }

        // ------------------------------------------------------------------
        // Queries
        // ------------------------------------------------------------------

        /// <summary>True if this army has been sent to another one.</summary>
        public static bool IsSender(Army army)
        {
            foreach (SendToArmy order in orders)
            {
                if (ReferenceEquals(order.Sender, army)) return true;
            }
            return false;
        }

        /// <summary>True if at least one army is on its way to this one.</summary>
        public static bool IsTarget(Army army)
        {
            foreach (SendToArmy order in orders)
            {
                if (ReferenceEquals(order.Target, army)) return true;
            }
            return false;
        }

        /// <summary>How close two armies must be for their detection circles to touch (never less than the arrival distance).</summary>
        public static float TouchDistance(Army a, Army b)
        {
            float radii = Mathf.Max(a.DetectionRadius, 0) + Mathf.Max(b.DetectionRadius, 0);
            return Mathf.Max(radii, Army.ArriveDistance);
        }

        public static bool Touching(Army a, Army b)
        {
            return Vector2.Distance(a.Position, b.Position) <= TouchDistance(a, b);
        }

        // ------------------------------------------------------------------
        // Sending and cancelling
        // ------------------------------------------------------------------

        /// <summary>
        /// Sends 'sender' to 'target' (see the class comment). Returns the order, or null if it was refused.
        /// If the armies already touch, they merge straight away and the returned order is already Finished.
        /// </summary>
        public static SendToArmy Send(Army sender, Army target)
        {
            if (sender == null || target == null) return null;

            if (ReferenceEquals(sender, target)) return Refuse(sender, "an army can't be sent to itself");
            if (!ArmyHandler.ArmyPairs.ContainsValue(sender) || !ArmyHandler.ArmyPairs.ContainsValue(target))
                return Refuse(sender, "both armies must exist in ArmyHandler");
            if (sender.Side != target.Side) return Refuse(sender, $"'{target.Name}' is on the other side");
            if (sender.AliveCount == 0) return Refuse(sender, "it has no living units");
            if (target.AliveCount == 0) return Refuse(sender, $"'{target.Name}' has no living units");
            if (IsTarget(sender)) return Refuse(sender, "other armies are on their way to it, so it can't be sent anywhere until they arrive");
            if (IsSender(target)) return Refuse(sender, $"'{target.Name}' is itself on its way to another army");

            County meeting = MeetingCounty(target);
            if (meeting == null) return Refuse(sender, $"'{target.Name}' has no route and isn't standing in a county, so there is nowhere to meet");

            Cancel(sender);   // sending it again replaces its old order

            SendToArmy order = new SendToArmy(sender, target, meeting);
            orders.Add(order);

            target.Hold();
            sender.Redirect(order.TempRoute);

            order.Step();   // already touching? then merge now
            return order;
        }

        /// <summary>
        /// Ends this sender's order: the target is released and carries on. The sender is not stopped; it finishes its
        /// move to the meeting county. Returns false if the army had no order.
        /// </summary>
        public static bool Cancel(Army sender)
        {
            for (int i = 0; i < orders.Count; i++)
            {
                if (ReferenceEquals(orders[i].Sender, sender))
                {
                    orders[i].Finish("cancelled");
                    return true;
                }
            }
            return false;
        }

        /// <summary>Steps every order. ArmyHandler calls this every frame, after the armies have moved.</summary>
        public static void UpdateAll()
        {
            if (orders.Count == 0) return;

            scratch.Clear();
            scratch.AddRange(orders);
            foreach (SendToArmy order in scratch)
            {
                order.Step();
            }
        }

        // ------------------------------------------------------------------
        // Internals
        // ------------------------------------------------------------------

        // On a route (heading for a stop, or feeding at one): its next stop. Otherwise it stands still: where it is.
        static County MeetingCounty(Army target)
        {
            if (target.State != Army.Phase.Idle && target.NextStopCounty != null) return target.NextStopCounty;
            return target.Stationed;
        }

        static SendToArmy Refuse(Army sender, string reason)
        {
            Debug.LogWarning($"SendToArmy: '{sender.Name}' can't be sent: {reason}.");
            return null;
        }

        void Step()
        {
            if (Finished) return;

            if (!ArmyHandler.ArmyPairs.ContainsValue(Sender) || !ArmyHandler.ArmyPairs.ContainsValue(Target))
            {
                Finish("one of the armies is gone");
                return;
            }
            if (Sender.AliveCount == 0 || Target.AliveCount == 0)
            {
                Finish("an army has no living units left");
                return;
            }
            if (Sender.Side != Target.Side)
            {
                Finish("the armies are no longer on the same side");
                return;
            }
            if (Sender.Route != TempRoute || Sender.PendingRoute != null)
            {
                Finish($"'{Sender.Name}' was given another route");
                return;
            }

            if (Touching(Sender, Target))
            {
                bool merged = ArmyHandler.Merge(Target, Sender);   // warns by itself if some units don't fit
                Finish(merged ? $"'{Sender.Name}' merged into '{Target.Name}'" : "the armies touch but couldn't fully merge");
            }
        }

        void Finish(string why)
        {
            if (Finished) return;
            Finished = true;
            orders.Remove(this);
            Target.Release();
            if (!string.IsNullOrEmpty(why)) Debug.Log($"SendToArmy: {why}.");
        }
    }
}
