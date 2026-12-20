# ASP.NET Core 8 (C#) Backend Architecture

High-throughput **ASP.NET Core 8** and **SQL Server** backend architecture PoCs built with pure .NET primitives. This project demonstrates how to solve real-world performance bottlenecks—such as CPU overhead, burst traffic write-loss, large-scale pagination, and concurrent update conflicts—without hiding behind heavy external middleware.

---

## Core Architecture Pillars

### 01. HTML Rendering & In-Memory Caching
Pre-rendered pages are cached in memory with **Brotli compression** to cut CPU overhead and deliver instant responses under heavy read traffic.
- **Tags:** `In-Memory Cache` · `Brotli`

### 02. Buffered POST Create (Zero-Loss Write Buffering)
Write requests are buffered and flushed using batch inserts (SQL Server **Table-Valued Parameters**), protecting the database connection pool and absorbing traffic bursts smoothly without losing data.
- **Tags:** `Zero-Loss` · `TVP Bulk Insert`

### 03. High-Volume GET & Pagination
Indexed SQL queries paired with lightweight pagination designed to retrieve **100K to 1M+ records** efficiently without degrading database memory or CPU.
- **Tags:** `SQL Indexed` · `Pagination`

### 04. Optimistic Concurrency Gate
Version-checked updates using `ROWVERSION` prevent silent overwrites and catch conflicts cleanly during simultaneous record modifications.
- **Tags:** `ROWVERSION` · `Conflict Safe`

### 05. Cache & Concurrency Control
Master data caching, cache-version validation, and gated concurrency work together to keep the entire backend predictable and stable under sustained load.
- **Tags:** `Rate & Gate` · `Stable Load`

---

## API Endpoints

| Feature | Action | Method | Endpoint |
| :--- | :--- | :---: | :--- |
| **HTML Rendering & Caching** | Cache Reset | `POST` / `GET` | `api/cache/clear-cached-pages` |
| **Buffered POST Create** | Submit Record | `POST` | `api/applications/create` |
| **Public Application** | Submit Page | `GET` | `api/applications/register` |
| **High-Volume GET & Pagination** | Paged Search | `GET` | `api/applications/get?pageIndex=0&filterContext=text` |
| **Optimistic Concurrency Gate** | Safe Update | `PUT` / `POST` | `api/applications/edit` |
| **Cache & Concurrency Control** | Fetch Occupations | `GET` | `api/cache/occupations` |
| **Cache & Concurrency Control** | Get Cache Version | `GET` | `api/cache/version` |
| **Cache & Concurrency Control** | Refresh Cache Entries | `GET` | `api/cache/refresh` |

---

## Public Application Flow
The repository includes a public-facing registration form (`/application/register`) for collecting applicant details and occupations:
- **NIC Number** (`199716200123` or `971620123V`)
- **Name with Initials**
- **Date of Birth**
- **Email Address**
- **Occupation** (served from cached master data)
- **Permanent Address**
- **Mobile Number**

---

## Tech Stack
- **Language & Framework:** C# 12 · .NET 8 · ASP.NET Core
- **Database:** SQL Server (Indexed Queries, TVP Bulk Inserts, `ROWVERSION`)
- **Frontend:** Razor Views · Bootstrap 5

---

## Design Philosophy
- **Zero-Bloat:** Pure .NET primitives with explicit control over I/O and memory.
- **Predictable Load:** Engineered for high throughput, zero data loss, and low-latency reads.
- **Production-Ready:** Measurable caching, pagination, and concurrency safeguards built in from day one.

---

## Author
**Dilakshana Hettiarachchi**  
Self-taught Software Engineer · .NET 8 & SQL Server Systems  
&copy; 2026 Dilakshana Hettiarachchi. Built with ASP.NET Core 8.
