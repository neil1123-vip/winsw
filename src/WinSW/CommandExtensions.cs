using System;
using System.CommandLine;
using System.Threading;
using System.Threading.Tasks;

namespace WinSW
{
    internal static class CommandExtensions
    {
        internal static void SetHandler(this Command command, Action handle)
        {
            command.SetAction(_ => handle());
        }

        internal static void SetHandler<T>(this Command command, Action<T> handle, Symbol symbol)
        {
            command.SetAction(result => handle(GetValue<T>(result, symbol)));
        }

        internal static void SetHandler<T>(this Command command, Func<T, int> handle, Symbol symbol)
        {
            command.SetAction(result => handle(GetValue<T>(result, symbol)));
        }

        internal static void SetHandler<T1, T2>(this Command command, Action<T1, T2> handle, Symbol symbol1, Symbol symbol2)
        {
            command.SetAction(result => handle(GetValue<T1>(result, symbol1), GetValue<T2>(result, symbol2)));
        }

        internal static void SetHandler<T1, T2, T3, T4>(this Command command, Action<T1, T2, T3, T4> handle, Symbol symbol1, Symbol symbol2, Symbol symbol3, Symbol symbol4)
        {
            command.SetAction(result => handle(
                GetValue<T1>(result, symbol1),
                GetValue<T2>(result, symbol2),
                GetValue<T3>(result, symbol3),
                GetValue<T4>(result, symbol4)));
        }

        internal static void SetHandler<T1, T2, T3>(this Command command, Action<T1, T2, T3, CancellationToken> handle, Symbol symbol1, Symbol symbol2, Symbol symbol3)
        {
            command.SetAction((result, cancellationToken) =>
            {
                handle(GetValue<T1>(result, symbol1), GetValue<T2>(result, symbol2), GetValue<T3>(result, symbol3), cancellationToken);
                return Task.CompletedTask;
            });
        }

        internal static void SetHandler<T1, T2, T3, T4>(this Command command, Action<T1, T2, T3, T4, CancellationToken> handle, Symbol symbol1, Symbol symbol2, Symbol symbol3, Symbol symbol4)
        {
            command.SetAction((result, cancellationToken) =>
            {
                handle(
                    GetValue<T1>(result, symbol1),
                    GetValue<T2>(result, symbol2),
                    GetValue<T3>(result, symbol3),
                    GetValue<T4>(result, symbol4),
                    cancellationToken);
                return Task.CompletedTask;
            });
        }

        private static T GetValue<T>(ParseResult result, Symbol symbol)
        {
            if (symbol is Argument<T> argument)
            {
                return result.GetValue(argument)!;
            }

            if (symbol is Option<T> option)
            {
                return result.GetValue(option)!;
            }

            throw new ArgumentException($"Unsupported command-line symbol type: {symbol.GetType()}.", nameof(symbol));
        }
    }
}
