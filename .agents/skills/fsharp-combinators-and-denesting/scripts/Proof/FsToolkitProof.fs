module Proof.FsToolkit

open System.Threading.Tasks
open FsToolkit.ErrorHandling
open FsToolkit.ErrorHandling.Operator.Result

type Customer = { Id: int; Name: string; DiscountCode: string option }
type Coupon = { Code: string; Percent: int }
type CheckoutInput = { Email: string; QtyText: string; CouponCode: string option }
type CheckoutOrder = { Email: string; Qty: int; DiscountPercent: int }

type CheckoutError =
    | CustomerNotFound of int
    | InvalidEmail of string
    | InvalidQty of string
    | CouponNotFound of string

let private assertEq label expected actual =
    if expected <> actual then
        failwith $"{label}: expected {expected}, got {actual}"

let private tryFindCustomer (id: int) =
    if id = 1 then Some { Id = 1; Name = "Ada"; DiscountCode = Some "SAVE10" }
    elif id = 2 then Some { Id = 2; Name = "Grace"; DiscountCode = None }
    else None

let private tryFindCoupon (code: string) =
    if code = "SAVE10" then Some { Code = "SAVE10"; Percent = 10 }
    else None

let private validateEmail (email: string) =
    if email.Contains '@' then Ok email else Error (InvalidEmail email)

let private validateQty (raw: string) =
    match System.Int32.TryParse raw with
    | true, q when q > 0 -> Ok q
    | _ -> Error (InvalidQty raw)

// --- 1. Heavy Option + Result mixing: result {} + Result.requireSome + Option.traverseResult ---

let nestedCustomerDiscount (customerId: int) =
    match tryFindCustomer customerId with
    | None -> Error (CustomerNotFound customerId)
    | Some customer ->
        match customer.DiscountCode with
        | None -> Ok 0
        | Some code ->
            match tryFindCoupon code with
            | None -> Error (CouponNotFound code)
            | Some coupon -> Ok coupon.Percent

let flatCustomerDiscount (customerId: int) =
    result {
        let! customer =
            tryFindCustomer customerId
            |> Result.requireSome (CustomerNotFound customerId)

        let! couponOpt =
            customer.DiscountCode
            |> Option.traverseResult (fun code ->
                tryFindCoupon code
                |> Result.requireSome (CouponNotFound code))

        return
            couponOpt
            |> Option.map (fun c -> c.Percent)
            |> Option.defaultValue 0
    }

// --- 2. Multi-step Option dependency: option {} ---

let flatOptionWorkflow (customerId: int) =
    option {
        let! customer = tryFindCustomer customerId
        let! code = customer.DiscountCode
        let! coupon = tryFindCoupon code
        return $"{customer.Name}:{coupon.Percent}%%"
    }

// --- 3. Result<'a option, 'err> with resultOption {} ---

let private lookupCustomerResult (id: int) : Result<Customer option, CheckoutError> =
    if id < 0 then Error (CustomerNotFound id)
    else Ok (tryFindCustomer id)

let private lookupCouponResult (code: string) : Result<Coupon option, CheckoutError> =
    Ok (tryFindCoupon code)

let flatResultOptionDiscount (customerId: int) : Result<int option, CheckoutError> =
    resultOption {
        let! customer = lookupCustomerResult customerId
        let! code = customer.DiscountCode
        let! coupon = lookupCouponResult code
        return coupon.Percent
    }

// --- 4. Apply (applicative lifting) on Option and Result ---

// FSharp.Core provides Option.map2 and Option.map3; a 1-line Option.apply handles 4+ arguments.
let private optionApply fOpt xOpt = Option.map2 (fun f x -> f x) fOpt xOpt

let private makeSummary (name: string) (percent: int) = $"{name}:{percent}%%"

let flatOptionApply (nameOpt: string option, pctOpt: int option) =
    optionApply (optionApply (Some makeSummary) nameOpt) pctOpt

let flatResultApply (nameRes: Result<string, CheckoutError>, pctRes: Result<int, CheckoutError>) =
    makeSummary <!> nameRes <*> pctRes

// --- 5. Applicative validation {} with and! (error accumulation) ---

let validateCheckout (input: CheckoutInput) : Validation<CheckoutOrder, CheckoutError> =
    validation {
        let! email = validateEmail input.Email
        and! qty = validateQty input.QtyText
        and! discount =
            input.CouponCode
            |> Option.traverseResult (fun code ->
                tryFindCoupon code
                |> Result.requireSome (CouponNotFound code)
                |> Result.map (fun c -> c.Percent))
            |> Result.map (Option.defaultValue 0)

        return { Email = email; Qty = qty; DiscountPercent = discount }
    }

// --- 6. Result.either, Result.eitherMap, and Result.teeError on both tracks ---

let renderDiscount (res: Result<int, CheckoutError>) =
    res
    |> Result.either
        (fun pct -> $"discount={pct}")
        (fun err -> $"error={err}")

let mapBothTracks (res: Result<int, CheckoutError>) =
    res
    |> Result.eitherMap
        (fun pct -> pct * 2)
        (fun err -> $"checkout-failed:{err}")

// --- 7. List.traverseResultM (fail-fast) vs List.traverseResultA (accumulate) ---

let parseAllFailFast (inputs: string list) =
    inputs |> List.traverseResultM validateQty

let parseAllAccumulate (inputs: string list) =
    inputs |> List.traverseResultA validateQty

// --- 8. taskResult {} for async I/O + Result + Option ---

let loadDiscountAsync (customerId: int) : Task<Result<int, CheckoutError>> =
    taskResult {
        let! customer =
            Task.FromResult (tryFindCustomer customerId)
            |> TaskResult.requireSome (CustomerNotFound customerId)

        let discount =
            customer.DiscountCode
            |> Option.bind tryFindCoupon
            |> Option.map (fun c -> c.Percent)
            |> Option.defaultValue 0

        return discount
    }

let run () =
    for id in [ 1; 2; 99 ] do
        assertEq $"customerDiscount({id})" (nestedCustomerDiscount id) (flatCustomerDiscount id)

    assertEq "option CE hit" (Some "Ada:10%") (flatOptionWorkflow 1)
    assertEq "option CE none" None (flatOptionWorkflow 2)
    assertEq "option CE missing" None (flatOptionWorkflow 99)

    assertEq "resultOption hit" (Ok (Some 10)) (flatResultOptionDiscount 1)
    assertEq "resultOption none" (Ok None) (flatResultOptionDiscount 2)
    assertEq "resultOption error" (Error (CustomerNotFound -1)) (flatResultOptionDiscount -1)

    assertEq "option apply" (Some "Ada:10%") (flatOptionApply (Some "Ada", Some 10))
    assertEq "option apply none" None (flatOptionApply (Some "Ada", None))
    assertEq "result apply" (Ok "Ada:10%") (flatResultApply (Ok "Ada", Ok 10))
    assertEq "result apply err" (Error (InvalidEmail "bad")) (flatResultApply (Error (InvalidEmail "bad"), Ok 10))

    let badInput = { Email = "bad"; QtyText = "nope"; CouponCode = Some "NOPE" }
    let accumulated = validateCheckout badInput
    assertEq
        "validation accumulates all 3 errors"
        (Error [ InvalidEmail "bad"; InvalidQty "nope"; CouponNotFound "NOPE" ])
        accumulated

    let goodInput = { Email = "a@b.com"; QtyText = "3"; CouponCode = Some "SAVE10" }
    assertEq
        "validation ok"
        (Ok { Email = "a@b.com"; Qty = 3; DiscountPercent = 10 })
        (validateCheckout goodInput)

    let loggedErrors = ResizeArray<CheckoutError> ()
    let observed =
        Error (CustomerNotFound 99)
        |> Result.teeError loggedErrors.Add
    assertEq "teeError preserves error" (Error (CustomerNotFound 99)) observed
    assertEq "teeError ran once" 1 loggedErrors.Count

    assertEq "either ok" "discount=10" (renderDiscount (Ok 10))
    assertEq "either err" "error=CustomerNotFound 99" (renderDiscount (Error (CustomerNotFound 99)))
    assertEq "eitherMap ok" (Ok 20) (mapBothTracks (Ok 10))
    assertEq "eitherMap err" (Error "checkout-failed:CustomerNotFound 99") (mapBothTracks (Error (CustomerNotFound 99)))

    assertEq "traverseM ok" (Ok [ 1; 2 ]) (parseAllFailFast [ "1"; "2" ])
    assertEq "traverseM fail-fast" (Error (InvalidQty "x")) (parseAllFailFast [ "1"; "x"; "y" ])
    assertEq "traverseA accumulate" (Error [ InvalidQty "x"; InvalidQty "y" ]) (parseAllAccumulate [ "1"; "x"; "y" ])

    assertEq "taskResult hit" (Ok 10) ((loadDiscountAsync 1).GetAwaiter().GetResult())
    assertEq "taskResult no coupon" (Ok 0) ((loadDiscountAsync 2).GetAwaiter().GetResult())
    assertEq "taskResult missing" (Error (CustomerNotFound 99)) ((loadDiscountAsync 99).GetAwaiter().GetResult())
