var razorpayCheckoutScript;

function ensureRazorpayCheckoutLoaded() {
    if (typeof window.Razorpay === "function") {
        return Promise.resolve();
    }

    if (!razorpayCheckoutScript) {
        razorpayCheckoutScript = new Promise(function (resolve, reject) {
            var script = document.createElement("script");
            script.src = "https://checkout.razorpay.com/v1/checkout.js";
            script.async = true;
            script.onload = resolve;
            script.onerror = function () {
                razorpayCheckoutScript = null;
                reject(new Error("Razorpay Checkout did not load. Check your internet connection and try again."));
            };
            document.head.appendChild(script);
        });
    }

    return razorpayCheckoutScript;
}

window.karshRazorpayCheckout = {
    open: async function (checkout, dotNetReference) {
        await ensureRazorpayCheckoutLoaded();

        var failureReported = false;
        var paymentSubmitted = false;
        var razorpay = new window.Razorpay({
            key: checkout.keyId,
            order_id: checkout.orderId,
            amount: checkout.amount,
            currency: checkout.currency,
            name: checkout.name,
            description: checkout.description,
            prefill: {
                name: checkout.customerName,
                email: checkout.customerEmail,
                contact: checkout.customerPhone
            },
            handler: function (response) {
                paymentSubmitted = true;
                dotNetReference.invokeMethodAsync(
                    "HandlePaymentSucceeded",
                    response.razorpay_order_id,
                    response.razorpay_payment_id,
                    response.razorpay_signature
                ).catch(function (error) {
                    console.error("Razorpay verification callback failed.", error);
                    dotNetReference.invokeMethodAsync(
                        "HandlePaymentVerificationCallbackError",
                        "Razorpay completed the payment, but the app could not verify it. Contact the restaurant before trying again."
                    ).catch(function (callbackError) {
                        console.error("Razorpay verification error callback failed.", callbackError);
                    });
                });
            },
            modal: {
                ondismiss: function () {
                    if (failureReported || paymentSubmitted) {
                        return;
                    }
                    dotNetReference.invokeMethodAsync("HandleCheckoutDismissed").catch(function (error) {
                        console.error("Razorpay dismiss callback failed.", error);
                    });
                }
            },
            theme: { color: "#b8864b" }
        });

        razorpay.on("payment.failed", function (response) {
            failureReported = true;
            var message = response && response.error && response.error.description
                ? response.error.description
                : "The payment was declined or could not be completed.";
            dotNetReference.invokeMethodAsync("HandlePaymentFailed", message).catch(function (error) {
                console.error("Razorpay failure callback failed.", error);
            });
        });

        razorpay.open();
    }
};
