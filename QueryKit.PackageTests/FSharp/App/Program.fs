open System.Linq
open System.Runtime.CompilerServices
open Domain
open QueryKit
open QueryKit.Generator.Tests

// Without NoInlining, the JIT runs the initializer of the C# project when it compiles main, and then the call has no effect.
[<MethodImpl(MethodImplOptions.NoInlining)>]
let load () = QueryKit.Generated.Shop_RegistrationShapes.Load()

[<EntryPoint>]
let main args =
    if args.Length = 0 then
        load ()

    let rows = [ Invoice(Total = 9m, Size = Size.Large); Invoice() ]
    printfn "%d" (rows.AsQueryable().ApplyQueryKitFilter("Total > 5").Count())
    Probe.Filter(rows, "Total", ">", 5m)
    Probe.Filter(rows, "Size", "==", Size.Large)
    0
