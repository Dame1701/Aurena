; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

 Rule ID   | Category     | Severity | Notes                                                                                                                                                         
-----------|--------------|----------|---------------------------------------------------------------------------------------------------------------------------------------------------------------
 AURUI001  | Threading    | Error    | ViewModel uses static Dispatcher.UIThread; marshal via ViewModelBase (docs/ui-threading.md)                                                                   
 AURBUS001 | Concurrency  | Error    | Fire-and-forget work in an IMemoryMessageBus subscriber escapes its serial queue (docs/message-bus.md)                                                        
 AURBUS002 | Concurrency  | Error    | Public entry point mutates IMemoryMessageBus-subscriber state off the serial lane; publish an event instead (docs/message-bus.md)                             
 AURBUS003 | Concurrency  | Error    | Synchronous Subscribe handler starts async work the bus cannot await; use SubscribeAsync and return the Task (docs/message-bus.md)                            
 AURID001  | Design       | Error    | Hand-rolled Guid-backed id struct; annotate with [PrefixedGuidId] and use the generator                                                                       
 AURMCP001 | Reliability  | Error    | Nullable MCP tool parameter has no default value; the SDK marks it required so the model omitting it fails binding                                            
 AUREVT001 | Immutability | Error    | Bus event (domain or integration) carries a live mutable TrackCollection; freeze to a TrackCollectionSnapshot or carry the CollectionId (CLAUDE.md)           
 AURWF001  | Design       | Error    | Plugin node's parameter type is declared in Aurena.Workflow.Abstractions; a node's parameters must live with its node (docs/workflow-engine-plan.md §17.2 R1) 
