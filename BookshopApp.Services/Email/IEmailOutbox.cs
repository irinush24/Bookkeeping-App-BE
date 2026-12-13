namespace BookshopApp.Services.Email;

// Where services drop emails once their change is saved. Delivery happens later, in the background,
// so a slow or broken mail server never slows or fails the action that caused the email.
public interface IEmailOutbox
{
    void Enqueue(EmailMessage message);
}
