namespace ClothShowroom.Domain.Enums;

public enum OrderStatus
{
    Pending,
    Paid,
    Shipped,
    Delivered,
    Cancelled
}

public enum PaymentMethod
{
    Cash,
    Card,
    MobileBanking,
    BankTransfer
}
