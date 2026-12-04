using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace FlexCore.SumTypes.Examples
{
    /// <summary>
    /// All three sum type kinds of SumTypeRule. Orders: a union, the variant stored inline, kind order = field order.
    /// Commands: a collect, the variant stored elsewhere (kind + bytes in a buffer), kind order = sorted by full name.
    /// Activities: a tagged struct, the variants side by side with the struct's own enum, for variants that hold class
    /// references (a union or collect needs unmanaged variants) or a savegamed layout that must not change.
    /// Every dispatch is a partial method: [SumDispatch] takes the default case body, [SumSwitchTemplate] writes it out.
    /// </summary>
    public partial class SumTypeUnified // partial: SumTypeRule reopens it to reach the nested Order, ICommand and Activity
    {
        public static void OrdersExample()
        {
            using var l = new NativeList<Order>(Allocator.Temp);
            l.Add(new OrderA());
            l.Add(new OrderB());
            foreach (var k in l)
            {
                // Can check if interruptable
                var i = k.IsInterruptable();
                k.Execute(new OrderContext());
            }

            // Staticall check interruptable
            default(OrderA).IsInterruptable(); // on fake instance
            // Using kind
            Order.IsInterruptable(Order.Types.OrderA);
        }

        public static unsafe void CommandsExample()
        {
            using var buf = new UnsafeAppendBuffer(0, 8, Allocator.Temp);
            var a = new CommandA();
            var b = new CommandB();
            buf.Add(a.GetKind());
            buf.Add(a);
            buf.Add(b.GetKind());
            buf.Add(b);

            var reader = buf.AsReader();
            while (!reader.EndOfBuffer)
            {
                var type = reader.ReadNext<ICommand.Types>();
                // Priority added as a "static per type data value"
                ICommand.GetPriority(type);
                ICommand.Execute(type, reader.ReadNext(ICommand.GetSize(type)), new CommandContext());
            }
        }

        public static void ActivitiesExample()
        {
            var activities = new[]
            {
                new Activity { Type = ActivityTypes.Follow, Follow = new FollowActivity { Leader = new Leader() } },
                new Activity { Type = ActivityTypes.Wait, Wait = new WaitActivity { Seconds = 2 } },
            };
            var context = new ActivityContext { DeltaTime = 0.5f };
            for (var i = 0; i < activities.Length; i++)
            {
                // By index, not foreach: Update changes the variant in place (WaitActivity counts down)
                activities[i].Update(ref context);
                var done = activities[i].IsDone(context);
            }
        }

        // ---- Orders: union ----

        public interface IOrder
        {
            bool Execute(OrderContext context);
            bool IsInterruptable();
        }

        [SumTypeUnion(typeof(IOrder))]
        [StructLayout(LayoutKind.Explicit)]
        public partial struct Order : IEquatable<Order> // IEquatable: the rule generates Equals (variants must be IEquatable too); ToString always
        {
            [FieldOffset(8)] public OrderA OrderA;
            [FieldOffset(8)] public OrderB OrderB;

            [SumDispatch] // instance: switch (Type) { case Types.OrderA: return OrderA.Execute(context); ... }
            public partial bool Execute(OrderContext context);

            [SumDispatch] // instance: switch (Type) { case Types.OrderA: return OrderA.IsInterruptable(); ... }
            public partial bool IsInterruptable();

            [SumDispatch] // static: (kind, void* data, args): calls the instance Execute on the variant at data
            public static unsafe partial bool Execute(Types kind, void* data, OrderContext context);

            [SumDispatch] // Static: switch (type) { case Types.OrderA: return IsInterruptable<OrderA>(); ... }
            public static partial bool IsInterruptable(Types type);

            public static bool IsInterruptable<T>() where T : unmanaged, IOrder => default(T).IsInterruptable();

            // Custom: the same four as templates. A template is the case body, stamped per variant: {TYPE} the variant
            // type, {NAME} the kind, {FIELD} the union field. Names outside Order need global::.
            [SumSwitchTemplate("return {FIELD}.Execute(context);")]
            public partial bool ExecuteCustom(OrderContext context);

            [SumSwitchTemplate("return {FIELD}.IsInterruptable();")]
            public partial bool IsInterruptableCustom();

            [SumSwitchTemplate("return global::Unity.Collections.LowLevel.Unsafe.UnsafeUtility.AsRef<{TYPE}>(data).Execute(context);")]
            public static unsafe partial bool ExecuteCustom(Types kind, void* data, OrderContext context);

            [SumSwitchTemplate("return IsInterruptable<{TYPE}>();")]
            public static partial bool IsInterruptableCustom(Types type);
        }

        public struct OrderContext
        {
        }

        public struct OrderA : IOrder, IEquatable<OrderA>
        {
            public bool Execute(OrderContext context) => true;
            public bool IsInterruptable() => true;
            public bool Equals(OrderA other) => true;
            public override int GetHashCode() => 0; // required (SUM041): Order is IEquatable, so every variant declares its hash
        }

        public struct OrderB : IOrder, IEquatable<OrderB>
        {
            public int Target;

            public bool Execute(OrderContext context) => true;
            public bool IsInterruptable() => false;
            public bool Equals(OrderB other) => Target == other.Target;
            public override string ToString() => $"Target {Target}"; // declared: Order.ToString shows "OrderB(Target 3)", else just "OrderB"
            public override int GetHashCode() => Target;             // declared: Order.GetHashCode mixes it in, else just the kind
        }

        // ---- Commands: collect ----

        [SumTypeCollectPartials] // Generate indices and types
        public partial interface ICommand
        {
            [SumDispatch] // (kind, void* data, args): calls the instance Execute on the variant at data
            public static unsafe partial bool Execute(Types kind, void* data, CommandContext context);
            bool Execute(CommandContext context);

            [SumDispatch] // switch (kind) { case Types.CommandA: return GetSize<CommandA>(); ... }
            public static partial int GetSize(Types kind);
            static int GetSize<T>() where T : unmanaged, ICommand => UnsafeUtility.SizeOf<T>();

            [SumDispatch]
            public static partial CommandPriority GetPriority(Types kind);
            static CommandPriority GetPriority<T>() where T : unmanaged, ICommand => default(T).GetPriority();
            CommandPriority GetPriority();

            // Custom: the same three as templates. No {FIELD}: a collect stores no variants.
            [SumSwitchTemplate("return global::Unity.Collections.LowLevel.Unsafe.UnsafeUtility.AsRef<{TYPE}>(data).Execute(context);")]
            public static unsafe partial bool ExecuteCustom(Types kind, void* data, CommandContext context);

            [SumSwitchTemplate("return GetSize<{TYPE}>();")]
            public static partial int GetSizeCustom(Types kind);

            [SumSwitchTemplate("return default({TYPE}).GetPriority();")] // no helper needed: the template is the generic body
            public static partial CommandPriority GetPriorityCustom(Types kind);
        }

        public struct CommandContext
        {
        }

        public enum CommandPriority { Low, High }

        public struct CommandA : ICommand
        {
            public bool Execute(CommandContext context) => true;
            public CommandPriority GetPriority() => CommandPriority.High;
        }

        public struct CommandB : ICommand
        {
            public bool Execute(CommandContext context) => true;
            public CommandPriority GetPriority() => CommandPriority.Low;
        }

        // ---- Activities: tagged ----

        public class Leader { } // a class: an activity that holds one can't be a union or collect variant

        public interface IActivity
        {
            void Update(ref ActivityContext context);
            bool IsDone(ActivityContext context);
        }

        // The struct's own enum, written by hand: savegames and other code keep using it. None has no field: like a union's
        // None, dispatching on it logs "Unknown kind". Give a kind that is dispatched a field, an empty struct if need be.
        public enum ActivityTypes { None, Follow, Wait }

        [SumTypeTagged(typeof(IActivity))] // KindField = "Type" is the default
        public partial struct Activity
        {
            public ActivityTypes Type;
            public FollowActivity Follow; // the field name is the enum member: that is the kind mapping
            public WaitActivity Wait;

            [SumDispatch] // switch (Type) { case ActivityTypes.Follow: Follow.Update(ref context); return; ... default: log, return; }
            public partial void Update(ref ActivityContext context);

            [SumDispatch] // switch (Type) { case ActivityTypes.Follow: return Follow.IsDone(context); ... default: log, return default; }
            public partial bool IsDone(ActivityContext context);

            // Custom: the same as IsDone, as a template. Instance only: a tagged struct has no Types for a static dispatch.
            [SumSwitchTemplate("return {FIELD}.IsDone(context);")]
            public partial bool IsDoneCustom(ActivityContext context);
        }

        public struct ActivityContext
        {
            public float DeltaTime;
        }

        public struct FollowActivity : IActivity
        {
            public Leader Leader;

            public void Update(ref ActivityContext context) { }
            public bool IsDone(ActivityContext context) => Leader == null;
        }

        public struct WaitActivity : IActivity
        {
            public float Seconds;

            public void Update(ref ActivityContext context) => Seconds -= context.DeltaTime;
            public bool IsDone(ActivityContext context) => Seconds <= 0;
        }
    }
}
