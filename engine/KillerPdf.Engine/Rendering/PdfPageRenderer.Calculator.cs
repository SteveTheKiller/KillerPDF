using System.Globalization;
using KillerPdf.Engine.Syntax;

namespace KillerPdf.Engine.Rendering;

public sealed partial class PdfPageRenderer
{
    /// <summary>
    /// A PostScript calculator (FunctionType 4) program compiled to one flat operation array and
    /// evaluated on a typed value stack, so per-pixel tint and shading evaluation does not box
    /// values, dispatch on operator strings, or copy the stack for copy and roll.
    /// </summary>
    /// <remarks>
    /// The body of a conditional stands where the file has it, and "if" and "ifelse" become jumps over
    /// it. Every jump goes forward, so one evaluation runs each operation at most once however long the
    /// program is, and neither compiling nor evaluating recurses. <see cref="FunctionWork"/> bounds what
    /// all evaluations of a page may cost together.
    /// </remarks>
    internal sealed class CalculatorProgram
    {
        private const int MaximumStack = 256;

        private enum Opcode : byte
        {
            // PushProcedure pushes a procedure that no conditional follows, and skips its body. Jump and
            // JumpUnless carry their target in Procedure, and JumpUnless the stack room it needs in Number.
            PushNumber, PushBoolean, PushProcedure, Jump, JumpUnless,
            Abs, Add, And, Atan, Bitshift, Ceiling, Copy, Cos, Cvi, Cvr, Div, Dup, Eq, Exch,
            Exp, False, Floor, Ge, Gt, Idiv, If, IfElse, Index, IndexConstant, Le, Ln, Log, Lt, Mod, Mul,
            Ne, Neg, Not, Or, Pop, Roll, RollConstant, Round, Sin, Sqrt, Sub, True, Truncate, Xor,
            // An operator this engine does not implement; it fails only when executed.
            Unknown
        }

        private enum Kind : byte { Number, Boolean, Procedure }

        private readonly struct Op(Opcode code, double number = 0, int procedure = -1)
        {
            public readonly Opcode Code = code;
            public readonly double Number = number;
            public readonly int Procedure = procedure;
        }

        private readonly record struct Value(Kind Kind, double Number);

        private static readonly Dictionary<string, Opcode> Operators = new(StringComparer.Ordinal)
        {
            ["abs"] = Opcode.Abs,
            ["add"] = Opcode.Add,
            ["and"] = Opcode.And,
            ["atan"] = Opcode.Atan,
            ["bitshift"] = Opcode.Bitshift,
            ["ceiling"] = Opcode.Ceiling,
            ["copy"] = Opcode.Copy,
            ["cos"] = Opcode.Cos,
            ["cvi"] = Opcode.Cvi,
            ["cvr"] = Opcode.Cvr,
            ["div"] = Opcode.Div,
            ["dup"] = Opcode.Dup,
            ["eq"] = Opcode.Eq,
            ["exch"] = Opcode.Exch,
            ["exp"] = Opcode.Exp,
            ["false"] = Opcode.False,
            ["floor"] = Opcode.Floor,
            ["ge"] = Opcode.Ge,
            ["gt"] = Opcode.Gt,
            ["idiv"] = Opcode.Idiv,
            ["if"] = Opcode.If,
            ["ifelse"] = Opcode.IfElse,
            ["index"] = Opcode.Index,
            ["le"] = Opcode.Le,
            ["ln"] = Opcode.Ln,
            ["log"] = Opcode.Log,
            ["lt"] = Opcode.Lt,
            ["mod"] = Opcode.Mod,
            ["mul"] = Opcode.Mul,
            ["ne"] = Opcode.Ne,
            ["neg"] = Opcode.Neg,
            ["not"] = Opcode.Not,
            ["or"] = Opcode.Or,
            ["pop"] = Opcode.Pop,
            ["roll"] = Opcode.Roll,
            ["round"] = Opcode.Round,
            ["sin"] = Opcode.Sin,
            ["sqrt"] = Opcode.Sqrt,
            ["sub"] = Opcode.Sub,
            ["true"] = Opcode.True,
            ["truncate"] = Opcode.Truncate,
            ["xor"] = Opcode.Xor
        };

        [ThreadStatic]
        private static Value[]? _sharedStack;

        private readonly List<string> _unknownOperators = [];
        private readonly string _description;
        private readonly Op[] _code;

        /// <summary>Compiles the program body after its opening brace was consumed.</summary>
        internal static CalculatorProgram Compile(PdfTokenizer tokenizer, string description) =>
            new(tokenizer, description);

        private CalculatorProgram(PdfTokenizer tokenizer, string description)
        {
            _description = description;
            var code = new List<Op>();
            // Where each open procedure starts, with the procedure that stands right before it, if any.
            var open = new Stack<(int Start, int Before)>();
            // The starts of the one or two procedures that were just closed, which a conditional takes.
            int last = -1, beforeLast = -1;
            // Constants are folded into the operator after them only from here on, never across a brace.
            int fence = 0;
            while (true)
            {
                PdfToken token = tokenizer.Read();
                if (token.Kind == PdfTokenKind.EndOfInput)
                    throw new FormatException($"A {_description} program is invalid.");
                if (token.Kind == PdfTokenKind.BraceEnd)
                {
                    if (!open.TryPop(out var procedure)) break;
                    code[procedure.Start] = new Op(Opcode.PushProcedure, procedure: code.Count);
                    (last, beforeLast, fence) = (procedure.Start, procedure.Before, code.Count);
                    continue;
                }
                if (token.Kind == PdfTokenKind.BraceStart)
                {
                    open.Push((code.Count, last));
                    code.Add(default);
                    (last, beforeLast, fence) = (-1, -1, code.Count);
                    continue;
                }
                int justClosed = last, closedBefore = beforeLast;
                last = beforeLast = -1;
                switch (token.Kind)
                {
                    case PdfTokenKind.Integer:
                    case PdfTokenKind.Real:
                        code.Add(new Op(Opcode.PushNumber, double.Parse(
                            token.ValueAsLatin1(), CultureInfo.InvariantCulture)));
                        break;
                    case PdfTokenKind.Boolean:
                        code.Add(new Op(Opcode.PushBoolean,
                            token.Value.Span.SequenceEqual("true"u8) ? 1 : 0));
                        break;
                    case PdfTokenKind.Keyword:
                        string keyword = token.ValueAsLatin1();
                        if (!Operators.TryGetValue(keyword, out Opcode operation))
                        {
                            _unknownOperators.Add(keyword);
                            code.Add(new Op(Opcode.Unknown, procedure: _unknownOperators.Count - 1));
                        }
                        else if (operation == Opcode.If && justClosed >= 0)
                            code[justClosed] = new Op(Opcode.JumpUnless, 1, code.Count);
                        else if (operation == Opcode.IfElse && closedBefore >= 0)
                        {
                            code[closedBefore] = new Op(Opcode.JumpUnless, 2, justClosed + 1);
                            code[justClosed] = new Op(Opcode.Jump, procedure: code.Count);
                        }
                        else if (operation == Opcode.Index && code.Count > fence
                            && code[^1].Code == Opcode.PushNumber
                            && TryConstantInteger(code[^1].Number, out int constantIndex))
                            code[^1] = new Op(Opcode.IndexConstant, procedure: constantIndex);
                        else if (operation == Opcode.Roll && code.Count > fence + 1
                            && code[^2].Code == Opcode.PushNumber
                            && code[^1].Code == Opcode.PushNumber
                            && TryConstantInteger(code[^2].Number, out int rolled)
                            && TryConstantInteger(code[^1].Number, out int shift))
                        {
                            code.RemoveAt(code.Count - 1);
                            code[^1] = new Op(Opcode.RollConstant, rolled, shift);
                        }
                        // Numeric values are stored as doubles, so cvr is already satisfied.
                        else if (operation != Opcode.Cvr) code.Add(new Op(operation));
                        break;
                    default:
                        throw new NotSupportedException();
                }
            }
            _code = [.. code];
        }

        private static bool TryConstantInteger(double value, out int result)
        {
            bool valid = value >= int.MinValue && value <= int.MaxValue
                && value == Math.Truncate(value);
            result = valid ? (int)value : 0;
            return valid;
        }

        /// <summary>Evaluates the program, clamping inputs to the domain and outputs to the range.</summary>
        internal void Evaluate(ReadOnlySpan<double> inputs, ReadOnlySpan<double> domain,
            ReadOnlySpan<double> range, Span<double> outputs, FunctionWork? work = null)
        {
            work?.ThrowIfSpent();
            Value[] stack = _sharedStack ??= new Value[MaximumStack];
            int count = 0;
            for (int index = 0; index < inputs.Length; index++)
                Push(stack, ref count, new Value(Kind.Number,
                    Math.Clamp(inputs[index], domain[index * 2], domain[index * 2 + 1])));
            long done = Execute(stack, ref count);
            work?.Spend(done);
            if (count < outputs.Length)
                throw new FormatException($"A {_description} program produced too few values.");
            int outputStart = count - outputs.Length;
            for (int index = 0; index < outputs.Length; index++)
            {
                Value value = stack[outputStart + index];
                if (value.Kind != Kind.Number)
                    throw new FormatException($"A {_description} calculator output is not numeric.");
                outputs[index] = Math.Clamp(value.Number, range[index * 2], range[index * 2 + 1]);
            }
        }

        private void Push(Value[] stack, ref int count, Value value)
        {
            if (value.Kind == Kind.Number && !double.IsFinite(value.Number) || count >= MaximumStack)
                throw new FormatException($"A {_description} calculator stack is invalid.");
            stack[count++] = value;
        }

        private Value PopValue(Value[] stack, ref int count)
        {
            if (count == 0)
                throw new FormatException($"A {_description} calculator stack underflowed.");
            return stack[--count];
        }

        private double Pop(Value[] stack, ref int count)
        {
            Value value = PopValue(stack, ref count);
            if (value.Kind == Kind.Number) return value.Number;
            throw new FormatException($"A {_description} calculator value is not numeric.");
        }

        private bool PopBoolean(Value[] stack, ref int count)
        {
            Value value = PopValue(stack, ref count);
            if (value.Kind == Kind.Boolean) return value.Number != 0;
            throw new FormatException($"A {_description} calculator value is not Boolean.");
        }

        private int PopInteger(Value[] stack, ref int count) => Integer(Pop(stack, ref count));

        private int Integer(double value)
        {
            if (value < int.MinValue || value > int.MaxValue || value != Math.Truncate(value))
                throw new FormatException($"A {_description} calculator integer is invalid.");
            return (int)value;
        }

        // The quotient has to exist and fit an integer, or the processor stops the division itself.
        private void RequireDivisor(int dividend, int divisor)
        {
            if (divisor == 0 || dividend == int.MinValue && divisor == -1)
                throw new FormatException($"A {_description} calculator division is invalid.");
        }

        private static Value Number(double value) => new(Kind.Number, value);
        private static Value Boolean(bool value) => new(Kind.Boolean, value ? 1 : 0);

        private static bool ValuesEqual(Value left, Value right) =>
            left.Kind == right.Kind && left.Number == right.Number;

        // Runs the program and returns how many steps it took. The operators that make up nearly all of a
        // real program run here, on a count the compiler can keep in a register. Everything else, and
        // every case one of them can't finish, goes to Operate, which has the full rules and the errors.
        private long Execute(Value[] stack, ref int stackCount)
        {
            Op[] code = _code;
            int count = stackCount;
            long steps = 0;
            for (int next = 0; next < code.Length; steps++)
            {
                ref readonly Op op = ref code[next++];
                switch (op.Code)
                {
                    case Opcode.PushNumber:
                        if ((uint)count >= (uint)stack.Length || !double.IsFinite(op.Number)) break;
                        stack[count++] = Number(op.Number);
                        continue;
                    case Opcode.PushProcedure:
                        {
                            int pushed = count;
                            Push(stack, ref pushed, new Value(Kind.Procedure, next));
                            count = pushed;
                            next = op.Procedure;
                            continue;
                        }
                    case Opcode.Jump:
                        next = op.Procedure;
                        continue;
                    case Opcode.JumpUnless:
                        {
                            if (count > MaximumStack - (int)op.Number)
                                throw new FormatException($"A {_description} calculator stack is invalid.");
                            int popped = count;
                            if (!PopBoolean(stack, ref popped)) next = op.Procedure;
                            count = popped;
                            continue;
                        }
                    case Opcode.If:
                    case Opcode.IfElse:
                        throw new FormatException(
                            $"A {_description} calculator conditional has no procedure in front of it.");
                    case Opcode.Dup:
                        if (count == 0 || (uint)count >= (uint)stack.Length) break;
                        stack[count] = stack[count - 1];
                        count++;
                        continue;
                    case Opcode.Pop:
                        if (count == 0) break;
                        count--;
                        continue;
                    case Opcode.Exch:
                        if (count < 2) break;
                        (stack[count - 1], stack[count - 2]) = (stack[count - 2], stack[count - 1]);
                        continue;
                    case Opcode.IndexConstant:
                        if ((uint)op.Procedure >= (uint)count || (uint)count >= (uint)stack.Length) break;
                        stack[count] = stack[count - op.Procedure - 1];
                        count++;
                        continue;
                    case Opcode.Add:
                    case Opcode.Sub:
                    case Opcode.Mul:
                        {
                            if (count < 2) break;
                            ref Value left = ref stack[count - 2];
                            Value right = stack[count - 1];
                            if ((left.Kind | right.Kind) != Kind.Number) break;
                            double result = op.Code == Opcode.Add ? left.Number + right.Number
                                : op.Code == Opcode.Sub ? left.Number - right.Number : left.Number * right.Number;
                            if (!double.IsFinite(result)) break;
                            left = Number(result);
                            count--;
                            continue;
                        }
                    case Opcode.Lt:
                    case Opcode.Gt:
                        {
                            if (count < 2) break;
                            ref Value left = ref stack[count - 2];
                            Value right = stack[count - 1];
                            if ((left.Kind | right.Kind) != Kind.Number) break;
                            left = Boolean(op.Code == Opcode.Lt ? left.Number < right.Number
                                : left.Number > right.Number);
                            count--;
                            continue;
                        }
                    case Opcode.Copy:
                    case Opcode.Roll:
                    case Opcode.RollConstant:
                        // These touch as many values as the stack holds, at most.
                        steps += count >> 2;
                        break;
                }
                int operated = count;
                Operate(op, stack, ref operated);
                count = operated;
            }
            stackCount = count;
            return steps;
        }

        private void Operate(in Op op, Value[] stack, ref int count)
        {
            switch (op.Code)
            {
                case Opcode.PushNumber: Push(stack, ref count, Number(op.Number)); break;
                case Opcode.PushBoolean: Push(stack, ref count, Boolean(op.Number != 0)); break;
                case Opcode.Abs: Push(stack, ref count, Number(Math.Abs(Pop(stack, ref count)))); break;
                case Opcode.Add:
                    {
                        double b = Pop(stack, ref count);
                        Push(stack, ref count, Number(Pop(stack, ref count) + b));
                        break;
                    }
                case Opcode.And: BinaryLogical(stack, ref count, op.Code); break;
                case Opcode.Atan:
                    {
                        double denominator = Pop(stack, ref count);
                        double numerator = Pop(stack, ref count);
                        double angle = Math.Atan2(numerator, denominator) * 180 / Math.PI;
                        Push(stack, ref count, Number(angle < 0 ? angle + 360 : angle));
                        break;
                    }
                case Opcode.Bitshift:
                    {
                        int shift = PopInteger(stack, ref count), value = PopInteger(stack, ref count);
                        Push(stack, ref count, Number(shift >= 32 || shift <= -32 ? 0
                            : shift >= 0 ? value << shift : (int)((uint)value >> -shift)));
                        break;
                    }
                case Opcode.Ceiling: Push(stack, ref count, Number(Math.Ceiling(Pop(stack, ref count)))); break;
                case Opcode.Cos: Push(stack, ref count, Number(Math.Cos(Pop(stack, ref count) * Math.PI / 180))); break;
                case Opcode.Copy:
                    {
                        int copies = PopInteger(stack, ref count);
                        if (copies < 0 || copies > count || count + copies > MaximumStack)
                            throw new FormatException($"A {_description} calculator copy is invalid.");
                        int start = count - copies;
                        for (int index = 0; index < copies; index++)
                            Push(stack, ref count, stack[start + index]);
                        break;
                    }
                case Opcode.Cvi: Push(stack, ref count, Number(Math.Truncate(Pop(stack, ref count)))); break;
                case Opcode.Cvr: break;
                case Opcode.Div:
                    {
                        double b = Pop(stack, ref count);
                        Push(stack, ref count, Number(Pop(stack, ref count) / b));
                        break;
                    }
                case Opcode.Dup:
                    {
                        Value value = PopValue(stack, ref count);
                        Push(stack, ref count, value);
                        Push(stack, ref count, value);
                        break;
                    }
                case Opcode.Eq:
                    {
                        Value right = PopValue(stack, ref count);
                        Push(stack, ref count, Boolean(ValuesEqual(PopValue(stack, ref count), right)));
                        break;
                    }
                case Opcode.Exch:
                    {
                        Value b = PopValue(stack, ref count), a = PopValue(stack, ref count);
                        Push(stack, ref count, b);
                        Push(stack, ref count, a);
                        break;
                    }
                case Opcode.Exp:
                    {
                        double exponent = Pop(stack, ref count);
                        Push(stack, ref count, Number(Math.Pow(Pop(stack, ref count), exponent)));
                        break;
                    }
                case Opcode.False: Push(stack, ref count, Boolean(false)); break;
                case Opcode.Floor: Push(stack, ref count, Number(Math.Floor(Pop(stack, ref count)))); break;
                case Opcode.Idiv:
                    {
                        int b = PopInteger(stack, ref count);
                        int a = PopInteger(stack, ref count);
                        RequireDivisor(a, b);
                        Push(stack, ref count, Number(a / b));
                        break;
                    }
                case Opcode.Index:
                    {
                        int index = PopInteger(stack, ref count);
                        if (index < 0 || index >= count)
                            throw new FormatException($"A {_description} calculator index is invalid.");
                        Push(stack, ref count, stack[count - index - 1]);
                        break;
                    }
                case Opcode.IndexConstant:
                    {
                        if (count >= MaximumStack)
                            throw new FormatException($"A {_description} calculator stack is invalid.");
                        int index = op.Procedure;
                        if (index < 0 || index >= count)
                            throw new FormatException($"A {_description} calculator index is invalid.");
                        stack[count] = stack[count - index - 1];
                        count++;
                        break;
                    }
                case Opcode.Ln: Push(stack, ref count, Number(Math.Log(Pop(stack, ref count)))); break;
                case Opcode.Log: Push(stack, ref count, Number(Math.Log10(Pop(stack, ref count)))); break;
                case Opcode.Mod:
                    {
                        int b = PopInteger(stack, ref count);
                        int a = PopInteger(stack, ref count);
                        RequireDivisor(a, b);
                        Push(stack, ref count, Number(a % b));
                        break;
                    }
                case Opcode.Mul:
                    {
                        double b = Pop(stack, ref count);
                        Push(stack, ref count, Number(Pop(stack, ref count) * b));
                        break;
                    }
                case Opcode.Neg: Push(stack, ref count, Number(-Pop(stack, ref count))); break;
                case Opcode.Ne:
                    {
                        Value right = PopValue(stack, ref count);
                        Push(stack, ref count, Boolean(!ValuesEqual(PopValue(stack, ref count), right)));
                        break;
                    }
                case Opcode.Not:
                    {
                        Value value = PopValue(stack, ref count);
                        if (value.Kind == Kind.Boolean) Push(stack, ref count, Boolean(value.Number == 0));
                        else if (value.Kind == Kind.Number)
                            Push(stack, ref count, Number(~Integer(value.Number)));
                        else throw new FormatException(
                            $"A {_description} calculator not value is invalid.");
                        break;
                    }
                case Opcode.Or: BinaryLogical(stack, ref count, op.Code); break;
                case Opcode.Lt:
                    {
                        double b = Pop(stack, ref count);
                        Push(stack, ref count, Boolean(Pop(stack, ref count) < b));
                        break;
                    }
                case Opcode.Le:
                    {
                        double b = Pop(stack, ref count);
                        Push(stack, ref count, Boolean(Pop(stack, ref count) <= b));
                        break;
                    }
                case Opcode.Gt:
                    {
                        double b = Pop(stack, ref count);
                        Push(stack, ref count, Boolean(Pop(stack, ref count) > b));
                        break;
                    }
                case Opcode.Ge:
                    {
                        double b = Pop(stack, ref count);
                        Push(stack, ref count, Boolean(Pop(stack, ref count) >= b));
                        break;
                    }
                case Opcode.Pop: PopValue(stack, ref count); break;
                case Opcode.Roll:
                    {
                        int shift = PopInteger(stack, ref count), rolled = PopInteger(stack, ref count);
                        if (rolled < 0 || rolled > count)
                            throw new FormatException($"A {_description} calculator roll is invalid.");
                        if (rolled == 0) break;
                        shift %= rolled;
                        if (shift < 0) shift += rolled;
                        if (shift == 0) break;
                        // Rotate in place with three reversals: no copy of the rolled values.
                        int start = count - rolled;
                        Array.Reverse(stack, start, rolled);
                        Array.Reverse(stack, start, shift);
                        Array.Reverse(stack, start + shift, rolled - shift);
                        break;
                    }
                case Opcode.RollConstant:
                    {
                        if (count > MaximumStack - 2)
                            throw new FormatException($"A {_description} calculator stack is invalid.");
                        int rolled = (int)op.Number;
                        if (rolled < 0 || rolled > count)
                            throw new FormatException($"A {_description} calculator roll is invalid.");
                        if (rolled == 0) break;
                        int shift = op.Procedure % rolled;
                        if (shift < 0) shift += rolled;
                        if (shift == 0) break;
                        int start = count - rolled;
                        Array.Reverse(stack, start, rolled);
                        Array.Reverse(stack, start, shift);
                        Array.Reverse(stack, start + shift, rolled - shift);
                        break;
                    }
                case Opcode.Round:
                    {
                        double value = Pop(stack, ref count), lower = Math.Floor(value);
                        Push(stack, ref count, Number(value - lower >= 0.5 ? lower + 1 : lower));
                        break;
                    }
                case Opcode.Sin: Push(stack, ref count, Number(Math.Sin(Pop(stack, ref count) * Math.PI / 180))); break;
                case Opcode.Sqrt: Push(stack, ref count, Number(Math.Sqrt(Pop(stack, ref count)))); break;
                case Opcode.Sub:
                    {
                        double b = Pop(stack, ref count);
                        Push(stack, ref count, Number(Pop(stack, ref count) - b));
                        break;
                    }
                case Opcode.True: Push(stack, ref count, Boolean(true)); break;
                case Opcode.Truncate: Push(stack, ref count, Number(Math.Truncate(Pop(stack, ref count)))); break;
                case Opcode.Xor: BinaryLogical(stack, ref count, op.Code); break;
                default:
                    throw new NotSupportedException(
                    $"Calculator operator {_unknownOperators[op.Procedure]} is not implemented.");
            }
        }

        private void BinaryLogical(Value[] stack, ref int count, Opcode code)
        {
            Value right = PopValue(stack, ref count), left = PopValue(stack, ref count);
            if (left.Kind == Kind.Boolean && right.Kind == Kind.Boolean)
            {
                bool a = left.Number != 0, b = right.Number != 0;
                Push(stack, ref count, Boolean(code switch
                {
                    Opcode.And => a && b,
                    Opcode.Or => a || b,
                    _ => a ^ b
                }));
            }
            else if (left.Kind == Kind.Number && right.Kind == Kind.Number)
            {
                int a = Integer(left.Number), b = Integer(right.Number);
                Push(stack, ref count, Number(code switch
                {
                    Opcode.And => a & b,
                    Opcode.Or => a | b,
                    _ => a ^ b
                }));
            }
            else throw new FormatException(
                $"A {_description} calculator logical value is invalid.");
        }
    }
}
