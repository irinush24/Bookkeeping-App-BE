# Database UML

Generated from `BookshopApp.Repository/Entities` and `BookshopApp.Repository/Configurations`.

```mermaid
classDiagram
  direction TB
  class User {
    +Id : int PK
    +GoogleId : string UQ
    +Email : string UQ
    +Name : string
    +PictureUrl : string?
    +Role : UserRole
    +CreatedAt : DateTime
  }
  class Book {
    +Id : int PK
    +Title : string
    +Author : string
    +Isbn : string? UQ
    +Description : string?
    +CoverUrl : string?
    +Price : decimal
    +Stock : int
    +IsArchived : bool
    +CreatedAt : DateTime
    +Version : xmin
  }
  class Genre {
    +Id : int PK
    +Name : string(50)
    +Slug : string(60) UQ
    +Description : string(500)?
    +CreatedAt : DateTime
    +UpdatedAt : DateTime
  }
  class BookGenre {
    +BookId : int PK,FK
    +GenreId : int PK,FK
  }
  class Request {
    +Id : int PK
    +UserId : int FK
    +BookId : int FK
    +Type : RequestType
    +Quantity : int
    +Status : RequestStatus
    +RequestedAt : DateTime
    +DecidedAt : DateTime?
    +DecidedByUserId : int? FK
    +PurchasePrice : decimal?
    +Version : xmin
  }
  class Loan {
    +Id : int PK
    +RequestId : int FK UQ
    +BorrowedAt : DateTime
    +DueAt : DateTime
    +ReturnedAt : DateTime?
    +ReturnRequestedAt : DateTime?
    +ExtendedAt : DateTime?
    +DueReminderSentAt : DateTime?
    +OverdueNoticeSentAt : DateTime?
    +Version : xmin
  }
  class Refund {
    +Id : int PK
    +PurchaseId : int FK
    +Status : RequestStatus
    +Reason : string(500)?
    +RequestedAt : DateTime
    +DecidedAt : DateTime?
    +DecidedByUserId : int? FK
    +Amount : decimal?
    +Version : xmin
  }
  class UserRole {
    <<enumeration>>
    Customer
    Admin
  }
  class RequestType {
    <<enumeration>>
    Borrow
    Buy
  }
  class RequestStatus {
    <<enumeration>>
    Pending
    Approved
    Rejected
    Cancelled
  }
  User "1" --> "0..*" Request : places
  User "0..1" --> "0..*" Request : decides
  Book "1" --> "0..*" Request : requested in
  Book "1" --> "0..*" BookGenre
  Genre "1" --> "0..*" BookGenre
  Request "1" --> "0..1" Loan : becomes
  Request "1" --> "0..*" Refund : purchase
  User "0..1" --> "0..*" Refund : decides
  User ..> UserRole
  Request ..> RequestType
  Request ..> RequestStatus
  Refund ..> RequestStatus
```

## Notes

- **UQ** = unique index. `Refund.PurchaseId` is unique only while `Status` is `Pending` or `Approved` (at most one live refund per purchase).
- **`Version : xmin`** maps to Postgres' `xmin` system column, used as an optimistic concurrency token.
- Every foreign key uses `DeleteBehavior.Restrict`: a referenced row can't be deleted.
- Enums are stored as strings (`'Pending'`, not `0`).
- `BookGenre` is the many-to-many join table; its key is `(BookId, GenreId)`.
