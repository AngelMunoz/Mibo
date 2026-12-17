module Proof.OptionResult

open System

type User = { Id: int; Email: string option; IsActive: bool }
type DomainError =
    | EmptyInput
    | InvalidFormat of string
    | OutOfRange of int
    | UserMessage of string

let private assertEq label expected actual =
    if expected <> actual then
        failwith $"{label}: expected {expected}, got {actual}"

// --- Option combinators: map, bind, filter, flatten, map2, orElseWith, defaultValue ---

let tryTrimNonEmpty (raw: string) =
    raw
    |> Option.ofObj
    |> Option.map (fun s -> s.Trim ())
    |> Option.filter (fun s -> s.Length > 0)

let nestedActiveEmail (userOpt: User option) =
    match userOpt with
    | Some user ->
        if user.IsActive then
            match user.Email with
            | Some raw ->
                match tryTrimNonEmpty raw with
                | Some email -> email.ToLowerInvariant ()
                | None -> "noreply@example.com"
            | None -> "noreply@example.com"
        else
            "noreply@example.com"
    | None -> "noreply@example.com"

let flatActiveEmail (userOpt: User option) =
    userOpt
    |> Option.filter (fun u -> u.IsActive)
    |> Option.bind (fun u -> u.Email)
    |> Option.bind tryTrimNonEmpty
    |> Option.map (fun s -> s.ToLowerInvariant ())
    |> Option.defaultValue "noreply@example.com"

let nestedFlatten (nested: int option option) =
    match nested with
    | Some (Some x) -> Some x
    | _ -> None

let flatFlatten (nested: int option option) = Option.flatten nested

let nestedFallback (primary: string option, fallback: unit -> string option) =
    match primary with
    | Some v -> Some v
    | None -> fallback ()

let flatFallback (primary: string option, fallback: unit -> string option) =
    primary |> Option.orElseWith fallback

let nestedCombine (a: int option, b: int option) =
    match a with
    | Some x ->
        match b with
        | Some y -> Some (x + y)
        | None -> None
    | None -> None

let flatCombine (a: int option, b: int option) =
    Option.map2 (+) a b

// --- Result combinators: Ok path (map, bind) and Error path (mapError, orElseWith, defaultWith) ---

let tryParseInt (raw: string) =
    if String.IsNullOrWhiteSpace raw then
        Error EmptyInput
    else
        match Int32.TryParse raw with
        | true, n -> Ok n
        | false, _ -> Error (InvalidFormat raw)

let checkRange (minVal: int, maxVal: int) (n: int) =
    if n >= minVal && n <= maxVal then Ok n else Error (OutOfRange n)

let formatError (err: DomainError) =
    match err with
    | EmptyInput -> UserMessage "value is required"
    | InvalidFormat s -> UserMessage $"'{s}' is not an integer"
    | OutOfRange n -> UserMessage $"{n} is out of range"
    | UserMessage _ -> err

let nestedParsePort (raw: string) =
    match tryParseInt raw with
    | Ok n ->
        match checkRange (1, 65535) n with
        | Ok valid -> Ok (valid + 1000)
        | Error e -> Error (formatError e)
    | Error e -> Error (formatError e)

let flatParsePort (raw: string) =
    raw
    |> tryParseInt
    |> Result.bind (checkRange (1, 65535))
    |> Result.map (fun valid -> valid + 1000)
    |> Result.mapError formatError

// Error-path recovery without nested match on Error
let recoverEmptyWithDefault (defaultPort: int) (res: Result<int, DomainError>) =
    match res with
    | Ok v -> Ok v
    | Error EmptyInput -> Ok defaultPort
    | Error other -> Error other

let flatRecoverEmpty (defaultPort: int) (raw: string) =
    raw
    |> tryParseInt
    |> FsToolkit.ErrorHandling.Result.orElseWith (function
        | EmptyInput -> Ok defaultPort
        | other -> Error other)
    |> Result.bind (checkRange (1, 65535))
    |> Result.mapError formatError

let nestedRecoverEmpty (defaultPort: int) (raw: string) =
    match tryParseInt raw with
    | Ok n ->
        match checkRange (1, 65535) n with
        | Ok valid -> Ok valid
        | Error e -> Error (formatError e)
    | Error EmptyInput ->
        match checkRange (1, 65535) defaultPort with
        | Ok valid -> Ok valid
        | Error e -> Error (formatError e)
    | Error e -> Error (formatError e)

// ValueOption parity on hot path
let flatValueOption (raw: string voption) =
    raw
    |> ValueOption.map (fun s -> s.Trim ())
    |> ValueOption.filter (fun s -> s.Length > 0)
    |> ValueOption.defaultValue "empty"

let run () =
    let users =
        [ None
          Some { Id = 1; Email = None; IsActive = true }
          Some { Id = 2; Email = Some "  "; IsActive = true }
          Some { Id = 3; Email = Some "  Alice@Example.COM "; IsActive = false }
          Some { Id = 4; Email = Some "  Alice@Example.COM "; IsActive = true } ]

    for u in users do
        assertEq "activeEmail" (nestedActiveEmail u) (flatActiveEmail u)

    assertEq "flatten Some Some" (nestedFlatten (Some (Some 42))) (flatFlatten (Some (Some 42)))
    assertEq "flatten Some None" (nestedFlatten (Some None)) (flatFlatten (Some None))
    assertEq "flatten None" (nestedFlatten None) (flatFlatten None)

    let mutable fallbackCalls = 0
    let fb () =
        fallbackCalls <- fallbackCalls + 1
        Some "backup"
    assertEq "orElseWith hit" (Some "primary") (flatFallback (Some "primary", fb))
    assertEq "orElseWith lazy" 0 fallbackCalls
    assertEq "orElseWith miss" (Some "backup") (flatFallback (None, fb))
    assertEq "orElseWith called" 1 fallbackCalls
    assertEq "nestedFallback parity" (nestedFallback (None, fun () -> Some "backup")) (flatFallback (None, fun () -> Some "backup"))

    assertEq "map2 both" (nestedCombine (Some 3, Some 4)) (flatCombine (Some 3, Some 4))
    assertEq "map2 missing" (nestedCombine (Some 3, None)) (flatCombine (Some 3, None))

    for input in [ ""; "abc"; "0"; "70000"; "8080" ] do
        assertEq $"parsePort({input})" (nestedParsePort input) (flatParsePort input)
        assertEq $"recoverEmpty({input})" (nestedRecoverEmpty 80 input) (flatRecoverEmpty 80 input)

    assertEq "voption some" "abc" (flatValueOption (ValueSome "  abc  "))
    assertEq "voption blank" "empty" (flatValueOption (ValueSome "   "))
    assertEq "voption none" "empty" (flatValueOption ValueNone)
