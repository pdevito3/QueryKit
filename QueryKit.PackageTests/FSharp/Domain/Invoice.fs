namespace Domain

type Size =
    | Small = 0
    | Large = 1

[<AllowNullLiteral>]
type Invoice() =
    member val Id = 0 with get, set
    member val Total = 0m with get, set
    member val Size = Size.Small with get, set
