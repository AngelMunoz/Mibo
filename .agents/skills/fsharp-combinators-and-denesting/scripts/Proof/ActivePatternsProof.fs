module Proof.ActivePatterns

open System

// Deep nested Discriminated Unions: Payment -> GatewayOutcome -> DeclineReason
type DeclineReason =
    | InsufficientFunds
    | ExpiredCard
    | RateLimited of retryAfterSec: int
    | NetworkTimeout of attempt: int

type GatewayOutcome =
    | Approved of authCode: string
    | Declined of DeclineReason

type PaymentMethod =
    | Card of last4: string * GatewayOutcome
    | BankTransfer of reference: string * GatewayOutcome

type OrderEvent =
    | PaymentProcessed of orderId: int * PaymentMethod
    | OrderCancelled of orderId: int * reason: string

type NextAction =
    | Fulfill of orderId: int * authCode: string
    | RetryPayment of orderId: int * waitSec: int
    | AskNewPaymentMethod of orderId: int * reason: string
    | CloseOrder of orderId: int * reason: string

let private assertEq label expected actual =
    if expected <> actual then
        failwith $"{label}: expected {expected}, got {actual}"

// --- Nested baseline (anti-pattern) ---

let nestedHandleEvent (evt: OrderEvent) =
    match evt with
    | OrderCancelled (orderId, reason) -> CloseOrder (orderId, reason)
    | PaymentProcessed (orderId, method) ->
        match method with
        | Card (_, outcome)
        | BankTransfer (_, outcome) ->
            match outcome with
            | Approved authCode -> Fulfill (orderId, authCode)
            | Declined decline ->
                match decline with
                | RateLimited sec -> RetryPayment (orderId, sec)
                | NetworkTimeout attempt ->
                    if attempt < 3 then RetryPayment (orderId, attempt * 5)
                    else AskNewPaymentMethod (orderId, "gateway unavailable")
                | InsufficientFunds -> AskNewPaymentMethod (orderId, "insufficient funds")
                | ExpiredCard -> AskNewPaymentMethod (orderId, "expired card")

// --- Active Patterns: single-case view + multi-case total partition + struct partial ---

// Single-case active pattern normalizes the nested PaymentMethod wrapper.
let (|Outcome|) (method: PaymentMethod) =
    match method with
    | Card (_, outcome)
    | BankTransfer (_, outcome) -> outcome

// Multi-case total active pattern partitions all DeclineReason outcomes exhaustively.
let (|RetryAfter|TerminalDecline|) (decline: DeclineReason) =
    match decline with
    | RateLimited sec -> RetryAfter sec
    | NetworkTimeout attempt when attempt < 3 -> RetryAfter (attempt * 5)
    | NetworkTimeout _ -> TerminalDecline "gateway unavailable"
    | InsufficientFunds -> TerminalDecline "insufficient funds"
    | ExpiredCard -> TerminalDecline "expired card"

let flatHandleEvent (evt: OrderEvent) =
    match evt with
    | OrderCancelled (orderId, reason) -> CloseOrder (orderId, reason)
    | PaymentProcessed (orderId, Outcome (Approved authCode)) -> Fulfill (orderId, authCode)
    | PaymentProcessed (orderId, Outcome (Declined (RetryAfter sec))) -> RetryPayment (orderId, sec)
    | PaymentProcessed (orderId, Outcome (Declined (TerminalDecline msg))) -> AskNewPaymentMethod (orderId, msg)

// --- Partial Active Patterns (with struct return & parameterization & AND composition) ---

[<return: Struct>]
let (|HasPrefix|_|) (prefix: string) (value: string) =
    if value.StartsWith (prefix, StringComparison.OrdinalIgnoreCase) then
        ValueSome (value.Substring prefix.Length)
    else
        ValueNone

[<return: Struct>]
let (|IntValue|_|) (value: string) =
    match Int32.TryParse value with
    | true, n -> ValueSome n
    | false, _ -> ValueNone

[<return: Struct>]
let (|Positive|_|) (n: int) =
    if n > 0 then ValueSome n else ValueNone

let nestedRoute (path: string) =
    if path.StartsWith ("/orders/", StringComparison.OrdinalIgnoreCase) then
        let rest = path.Substring 8
        match Int32.TryParse rest with
        | true, id ->
            if id > 0 then $"order:{id}"
            else "invalid"
        | false, _ -> "invalid"
    elif path.StartsWith ("/health", StringComparison.OrdinalIgnoreCase) then
        "ok"
    else
        "not-found"

let flatRoute (path: string) =
    match path with
    | HasPrefix "/orders/" (IntValue (Positive id)) -> $"order:{id}"
    | HasPrefix "/orders/" _ -> "invalid"
    | HasPrefix "/health" _ -> "ok"
    | _ -> "not-found"

// Composing partial patterns with AND (&)
[<return: Struct>]
let (|NonEmpty|_|) (s: string) =
    if String.IsNullOrWhiteSpace s then ValueNone else ValueSome (s.Trim ())

[<return: Struct>]
let (|MaxLen|_|) (limit: int) (s: string) =
    if s.Length <= limit then ValueSome () else ValueNone

let classifyTag (raw: string) =
    match raw with
    | NonEmpty trimmed & MaxLen 12 -> $"valid:{trimmed}"
    | NonEmpty _ -> "too-long"
    | _ -> "empty"

let run () =
    let events =
        [ OrderCancelled (1, "user")
          PaymentProcessed (2, Card ("4242", Approved "AUTH-1"))
          PaymentProcessed (3, BankTransfer ("REF-9", Approved "AUTH-2"))
          PaymentProcessed (4, Card ("4242", Declined (RateLimited 30)))
          PaymentProcessed (5, Card ("4242", Declined (NetworkTimeout 2)))
          PaymentProcessed (6, Card ("4242", Declined (NetworkTimeout 3)))
          PaymentProcessed (7, BankTransfer ("REF-8", Declined InsufficientFunds))
          PaymentProcessed (8, Card ("1111", Declined ExpiredCard)) ]

    for evt in events do
        assertEq $"handleEvent({evt})" (nestedHandleEvent evt) (flatHandleEvent evt)

    for path in [ "/orders/42"; "/ORDERS/7"; "/orders/0"; "/orders/-5"; "/orders/abc"; "/health"; "/other" ] do
        assertEq $"route({path})" (nestedRoute path) (flatRoute path)

    assertEq "tag valid" "valid:fsharp" (classifyTag "  fsharp  ")
    assertEq "tag too-long" "too-long" (classifyTag "this-tag-is-far-too-long")
    assertEq "tag empty" "empty" (classifyTag "   ")
