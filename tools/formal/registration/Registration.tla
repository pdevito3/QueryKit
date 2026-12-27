------------------------------ MODULE Registration ------------------------------
(* How the shapes of many assemblies reach QueryKit when threads start the assemblies and read the shapes at the same time.

   Each label is one step that other threads can see the effect of, and its name starts with the C# method that it stands for:
   Register, AddSource, LoadSources, Of, and SoundsLike    QueryKit/Generated/QueryKitMetadata.cs
   ReadShape, ExchangeShape, and ReadShapeAgain in Of      Entry<T>.Shape in the same file
   Find                                                    TypeShape.Find and TypeShape<T>.Current in QueryKit/Generated/TypeShape.cs
   Module and Class                                        the code that QueryKit.Generator/RegistrationEmitter.cs writes
   Initialize                                              the .NET runtime, when it starts a module initializer or a static constructor *)
EXTENDS Integers, Sequences, FiniteSets, TLC

CONSTANTS Threads, Starts

(* Shared references Domain, and Domain references Deep. Domain declares Order. Both Shared and Domain
   register a shape of Order, and the shape of an assembly has one member with the name of the assembly. *)
Assemblies == {"Shared", "Domain", "Deep"}
Types == {"Order", "Part"}
References == [Shared |-> <<"Domain">>, Domain |-> <<"Deep">>, Deep |-> <<>>]
Shapes == [Shared |-> <<"Order">>, Domain |-> <<"Order">>, Deep |-> <<"Part">>]
SoundsLikeMethods == [Shared |-> {}, Domain |-> {}, Deep |-> {"Db"}]
Declares == [Order |-> "Domain", Part |-> "Deep"]

Finished == -1
Nobody == 0
Null == <<>>
Range(s) == {s[i] : i \in DOMAIN s}

\* What one assembly registers, as pairs of a key and the assembly
Registrations(assembly) == (Range(Shapes[assembly]) \cup SoundsLikeMethods[assembly]) \X {assembly}

(* --algorithm registration {
variables
    start \in Starts;
    operation = start.operation;
    \* The assemblies that have a module initializer of their own, which uses a filter. It runs before the generated one.
    filtering = start.filtering;

    \* QueryKitMetadata. An entry is its array of factories, and a shape is the list of its members.
    sources = start.sources;
    entry = [t \in Types |-> Null];
    shape = <<>>;
    byType = {};
    soundsLike = {};

    \* The runtime: the thread that runs each initializer, and the initializer that each thread waits for
    owner = [x \in {"module", "class"} \X Assemblies |-> Nobody];
    waitsFor = [t \in Threads |-> Null];

    \* The result of the last lookup of each thread
    found = [t \in Threads |-> Null];

    \* Only for the properties: the calls that returned, and what lookups did not find
    added = Range(sources);
    registered = {};
    missedRegistered = {};
    missedReachable = {};

define {
    RECURSIVE RunsOrWaitsFor(_, _)
    RunsOrWaitsFor(initializer, thread) ==
        \/ owner[initializer] = thread
        \/ /\ owner[initializer] \in Threads
           /\ waitsFor[owner[initializer]] # Null
           /\ RunsOrWaitsFor(waitsFor[owner[initializer]], thread)

    RECURSIVE Reach(_, _)
    Reach(assemblies, closed) ==
        LET next == assemblies \cup UNION {Range(References[a]) : a \in assemblies \ closed}
        IN IF next = assemblies THEN assemblies \ closed ELSE Reach(next, closed)

    \* A lookup inside an initializer cannot wait for a registration that waits for that initializer.
    Impossible(thread) == {a \in Assemblies : RunsOrWaitsFor(<<"class", a>>, thread)}

    Reachable(thread, asked) == UNION {Registrations(a) : a \in Reach(asked.added, Impossible(thread))}

    RegisteredIsFound == missedRegistered = {}
    ReachableIsFound == missedReachable = {}
    NothingIsLost ==
        /\ added \subseteq Range(sources)
        /\ \A r \in registered :
            IF r[1] \in Types THEN r[2] \in Range(entry[r[1]]) ELSE r[1] \in soundsLike
}

macro CheckRegistered(asked, wanted, seen) {
    missedRegistered := missedRegistered \cup ((asked.registered \cap wanted) \ seen);
}

macro CheckReachable(asked, wanted, seen) {
    missedReachable := missedReachable \cup ((Reachable(self, asked) \cap wanted) \ seen);
}

macro ReturnShape() {
    found[self] := shape[<<target, factories>>];
    CheckRegistered(askedOf, {target} \X Assemblies, {target} \X Range(shape[<<target, factories>>]));
}

procedure Initialize(what = Null)
    variables next = 1;
{
Initialize_Enter:
    \* The runtime lets a thread go on when it runs the initializer itself, and when waiting would close a cycle.
    if (owner[what] = Finished \/ RunsOrWaitsFor(what, self)) { return; }
    else if (owner[what] = Nobody) {
        owner[what] := self;
        if (what[1] = "class") { goto Class_AddSource; }
        else if (what[2] \in filtering) { call Of(FALSE, Shapes[what[2]][1]); goto Module_Start; }
        else { goto Module_Start; }
    }
    else {
        either { waitsFor[self] := what; }
        \* A call that is already compiled does not check the module, so it does not wait for it.
        or { await what[1] = "module"; return; }
    };
Initialize_Wait:
    await owner[what] = Finished;
    waitsFor[self] := Null;
    return;
Module_Start:
    call Initialize(<<"class", what[2]>>);
    goto Initialize_Leave;
Class_AddSource:
    if (next <= Len(References[what[2]])) {
        next := next + 1;
        call AddSource(References[what[2]][next - 1]);
        goto Class_AddSource;
    } else { next := 1; };
Class_Load:
    \* The runtime starts the module that declares T before it runs Register<T>.
    if (next <= Len(Shapes[what[2]])) { call Initialize(<<"module", Declares[Shapes[what[2]][next]]>>); }
    else if (SoundsLikeMethods[what[2]] = {}) { goto Initialize_Leave; }
    else { goto RegisterSoundsLike_TryAdd; };
Class_Register:
    next := next + 1;
    call Register(Shapes[what[2]][next - 1], what[2]);
    goto Class_Load;
RegisterSoundsLike_TryAdd:
    soundsLike := soundsLike \cup SoundsLikeMethods[what[2]];
    registered := registered \cup (SoundsLikeMethods[what[2]] \X {what[2]});
Initialize_Leave:
    owner[what] := Finished;
    return;
}

procedure Register(type = "", create = "")
    variables current = Null;
{
Register_Read:
    current := entry[type];
Register_CompareExchange:
    if (entry[type] = current) { entry[type] := Append(current, create); }
    else { goto Register_Read; };
Register_TryAdd:
    byType := byType \cup {type};
    registered := registered \cup {<<type, create>>};
    return;
}

procedure AddSource(load = "")
    variables read = Null;
{
AddSource_Read:
    read := sources;
AddSource_CompareExchange:
    if (sources = read) { sources := Append(read, load); added := added \cup {load}; return; }
    else { goto AddSource_Read; };
}

procedure LoadSources()
    variables i = 1;
{
LoadSources_Read:
    if (i > Len(sources)) { return; }
    \* Nothing changes a finished initializer, so its two checks are no steps of their own.
    else if (owner[<<"module", sources[i]>>] = Finished /\ owner[<<"class", sources[i]>>] = Finished) { i := i + 1; goto LoadSources_Read; }
    else { call Initialize(<<"module", sources[i]>>); };
LoadSources_Class:
    i := i + 1;
    call Initialize(<<"class", sources[i - 1]>>);
    goto LoadSources_Read;
}

procedure Of(byItsType = FALSE, target = "")
    variables askedOf = [added |-> added, registered |-> registered]; again = FALSE; factories = Null;
{
Of_TryGetValue:
    \* Only Of(Type) reads the dictionary. Of<T>() starts at the slot.
    if (~byItsType) { goto Of_ReadEntry; }
    else if (target \notin byType) { goto Of_Null; };
Of_ReadEntry:
    if (entry[target] = Null) { goto Of_Null; }
    else { factories := entry[target]; };
Of_ReadShape:
    if (<<target, factories>> \in DOMAIN shape) { ReturnShape(); return; };
Of_ExchangeShape:
    if (<<target, factories>> \notin DOMAIN shape) { shape := (<<target, factories>> :> factories) @@ shape; };
Of_ReadShapeAgain:
    ReturnShape();
    return;
Of_Null:
    if (~again) { again := TRUE; call LoadSources(); goto Of_TryGetValue; }
    else {
        found[self] := Null;
        CheckRegistered(askedOf, {target} \X Assemblies, {});
        CheckReachable(askedOf, {target} \X Assemblies, {});
        return;
    };
}

\* The caller holds a shape of Order that does not have the member.
procedure Find(member = "")
    variables askedFind = [added |-> added, registered |-> registered];
{
Find_LoadSources:
    call LoadSources();
Find_Current:
    call Of(FALSE, "Order");
Find_SearchAgain:
    CheckRegistered(askedFind, {<<"Order", member>>}, {"Order"} \X Range(found[self]));
    CheckReachable(askedFind, {<<"Order", member>>}, {"Order"} \X Range(found[self]));
    return;
}

procedure SoundsLike()
    variables askedSoundsLike = [added |-> added, registered |-> registered];
{
SoundsLike_ContainsKey:
    if ("Db" \notin soundsLike) { call LoadSources(); };
SoundsLike_GetValue:
    if ("Db" \notin soundsLike) {
        CheckRegistered(askedSoundsLike, {"Db"} \X Assemblies, {});
        CheckReachable(askedSoundsLike, {"Db"} \X Assemblies, {});
    };
    return;
}

fair process (thread \in Threads)
{
Operation:
    if (operation[self][1] = "touch") { call Initialize(<<"module", operation[self][2]>>); goto Done; }
    else if (operation[self][1] = "SoundsLike") { call SoundsLike(); goto Done; }
    else { call Of(operation[self][1] = "Of(Type)", operation[self][2]); };
Operation_Search:
    if (operation[self][2] # "Order" \/ found[self] = Null) { goto Done; }
    else {
        with (name \in {"Shared", "Domain"}) {
            if (name \in Range(found[self])) { goto Done; }
            else { call Find(name); goto Done; }
        }
    };
}
} *)

\* A lost thread shows as a state that no step leaves, and an endless retry as a loop.
EveryOperationEnds == Termination

\* Threads are alike, so one order of the same operations is enough.
Operations(list) == {[t \in Threads |-> list[f[t]]] : f \in {f \in [Threads -> DOMAIN list] : \A a, b \in Threads : a < b => f[a] <= f[b]}}

TouchShared == <<"touch", "Shared">>
TouchDomain == <<"touch", "Domain">>
OfOrder == <<"Of<T>", "Order">>
OfTypeOrder == <<"Of(Type)", "Order">>
OfPart == <<"Of(Type)", "Part">>
SoundsLikeDb == <<"SoundsLike", "Db">>

\* What the app references: only Shared, both, or only Domain. In the last case, Shared is a plugin that the app loads itself.
AppReferences == {<<"Shared">>, <<"Domain", "Shared">>, <<"Domain">>}

PairStarts == [
    operation: Operations(<<TouchShared, TouchDomain, OfOrder, OfTypeOrder, OfPart, SoundsLikeDb>>),
    filtering: SUBSET {"Shared", "Domain"},
    sources: AppReferences]

\* The filter in Domain closes a cycle: Shared waits for Domain to register Order, and the filter waits for Shared as a source.
TripleStarts == [
    operation: {<<TouchShared, TouchDomain, lookup>> : lookup \in {OfOrder, OfTypeOrder, OfPart, SoundsLikeDb}},
    filtering: {{"Domain"}},
    sources: AppReferences]

EndStarts == [
    operation: Operations(<<TouchShared, TouchDomain, OfTypeOrder, SoundsLikeDb>>),
    filtering: {{"Domain"}},
    sources: AppReferences]
=================================================================================
