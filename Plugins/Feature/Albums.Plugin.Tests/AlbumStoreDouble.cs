// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.CompilerServices;
using Albums.Plugin.Data.Repository;

// NSubstitute's proxy generator has to see the internal double below.
[assembly: InternalsVisibleTo("DynamicProxyGenAssembly2")]

namespace Albums.Plugin.Tests;

// Both halves of the album store behind one substitute, for tests whose subject resolves the reader and the
// writer from the same scope (the real repository is one scoped object behind both ports).
internal interface IAlbumStoreDouble : IAlbumReader, IAlbumWriter;
