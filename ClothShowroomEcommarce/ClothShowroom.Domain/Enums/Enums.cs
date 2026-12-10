namespace ClothShowroom.Domain.Enums;

public enum OrderStatus
{
    Pending,
    Confirmed,
    Packed,
    ReadyForPickup,
    Shipped,
    Delivered,
    Cancelled
}

public enum OrderChannel
{
    Online,
    Counter
}

public enum PaymentMethod
{
    Cash,
    Card,
    MobileBanking,
    BankTransfer,
    Bkash,
    Nagad
}

public enum PaymentStatus
{
    Unpaid,
    Partial,
    Paid
}

public enum CartSnapshotStatus
{
    Active,
    Converted,
    Cleared
}

public enum StockMovementType
{
    Purchase,
    Sale,
    OrderCancelled,
    Adjustment
}
