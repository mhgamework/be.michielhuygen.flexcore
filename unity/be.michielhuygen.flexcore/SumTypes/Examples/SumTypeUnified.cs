using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace FlexCore.SumTypes.Examples
{
    /// <summary>
    /// Both sum type kinds of SumTypeRule. Orders: a union, the variant stored inline, kind order = field order.
    /// Commands: a collect, the variant stored elsewhere (kind + bytes in a buffer), kind order = sorted by full name.
    /// Every dispatch is a partial method: [SumDispatch] takes the default case body, [SumSwitchTemplate] writes it out.
    /// </summary>
    public partial class SumTypeUnified // partial: SumTypeRule reopens it to reach the nested Order and ICommand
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
    }
}
