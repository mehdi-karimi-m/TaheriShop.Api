namespace TaheriShop.Infrastructure.Identity.Sms;

public sealed class SmsDeliveryException() : Exception("The verification message could not be submitted to the SMS provider.");
