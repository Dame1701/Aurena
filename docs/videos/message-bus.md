# Aurena Architectural Dive

## The message bus

### What is it?

A message bus is a communication mechanism that allows components to publish and subscribe to messages without needing direct references to each other.

In its most basic form it has two methods: publish and subscribe.

Publish is how a message is sent. Subscribe is how a component registers that it is interested in receiving a particular type of message.

You can have multiple publishers and multiple subscribers. Subscribers generally subscribe to a specific message type. When, for example, a message of type TrackChangedEvent is published, all subscribers listening for this message type will receive the update.

There are different types of message buses. In a distributed system this could be an external service such as RabbitMQ or Azure Service Bus. In Aurena, the message bus is an in-process application service that allows the different parts of the application and plugins to communicate without creating direct dependencies between them.

Aurena uses a publish-subscribe model. It is a message bus in one of its simplest forms. However, it adds one important guarantee on top: every subscriber gets its own serial FIFO queue. That means each subscriber sees the messages it cares about one at a time, in the order they were published — while different subscribers still run concurrently, so a slow one only holds up its own queue and never the rest of the bus. That per-subscriber ordering turns out to be load-bearing — it lets a subscriber safely read, modify and write its own state without locking — but that's the subject for a whole video which I will be making soon.

### Why?

A message bus allows several things.

**A way to notify multiple components that something has happened without creating a complex calling hierarchy**

Imagine the TrackChangedEvent.

What sorts of things might want to be notified when the currently playing track changes?

The playback engine itself maybe needs to react. The UI needs to update the currently playing track display. The service responsible for sending Server Side Events to the web remote needs to notify connected clients.

These become three separate subscribers all listening for the same TrackChangedEvent.

Without a message bus, the playback component would need to know about all these other components and call them directly.

Over time this creates a complex web of dependencies where every component starts knowing about every other component.

**A way to decouple components**

One component publishes a message. Two or more components receive it. None of these components need to know anything about each other. They only need to know what the message means and how they should individually respond to it.

This is particularly useful in Aurena because it allows plugins to integrate into the application without the core application needing to know they exist.

A new plugin can subscribe to existing events and react to them without modifying the core system. The core publishes a message and the interested components decide whether they want to listen.

### The downside

With all these advantages, message buses sound like the holy grail there must be a catch?

While they certainly have many advantages, the chief being that they encourage modular, decoupled code and help prevent tightly coupled spaghetti architectures, they do have their own problems.

The biggest challenge is that they make the flow of execution less obvious.

With a traditional method call, you can follow the code path directly:

Component A calls Component B, which calls Component C.

The debugger works exactly as you expect.

With a message bus, that relationship is hidden behind the message.

Component A publishes an event. The publish doesn't return anything, and Component A carries on immediately — it will have no idea whether Component B, C, or D are even listening. But the work isn't *forgotten*: the bus hands the event to each interested subscriber's queue and makes sure every handler runs. In Aurena we're careful to call this a **dispatch** rather than "fire and forget" — the caller walks away, but the bus doesn't. ("Fire and forget" is reserved for the bug where a piece of work is genuinely dropped and nobody is tracking it.) And those subscribers might then publish further messages of their own.

Tracing an operation can become significantly more difficult, particularly when messages have multiple subscribers and when those subscribers kick off further publish events for other message types.

It can be hard to trace one operation through the system. The debugger does not work in the same way you are used to. You cannot simply follow the execution path from beginning to end anymore, and you cannot always immediately tell which events belong to which operation.

It also introduces a discoverability problem. If you look at a component publishing an event, you cannot necessarily see all the consequences of that action. You need good naming, documentation, logging, and tooling to understand how messages flow through the system.

### A different way of thinking

Using a message bus requires a different way of thinking.

You have to simultaneously think about the effect a received message has on a single component while at the same time keeping in mind the effect on the system as a whole.

It is a bit like rubbing your tummy while patting your head.

You need to understand:

* What does this message mean to the component receiving it?
* What other parts of the system might react?
* Could those reactions trigger further messages?

This is powerful, but it requires discipline.

A message bus should not replace every method call. Not every interaction needs to become an event. Events work best when they represent meaningful things that have happened in the system.

For example:

* TrackStartedEvent
* AlbumImportedEvent
* LibraryUpdatedEvent

These represent facts about the system.
Using events for every small internal operation can make the system much harder to understand.

### Making it easier to debug

There are things we can do to help with this.

The most important is attaching a correlation ID to each operation and logging the publishers and subscribers involved. This provides a way to trace a single operation through the system, but it does require more work. You still need to aggregate the events by correlation ID, and you need timestamps so you can correctly understand the order in which things happened.

This often requires additional tooling to visualise and trace the flow of events.

Which is why production event-driven systems often use structured logging and distributed tracing.

As you can see, debugging can become a more complex affair. The trade-off is that you gain a much more modular and extensible architecture, but you need different tools and practices to understand what is happening inside the system.
