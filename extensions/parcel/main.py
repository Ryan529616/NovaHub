"""Offline conversation for testing files, images and original-message navigation."""
import base64
from hub_sdk import MessagingConnector, serve


class Parcel(MessagingConnector):
    def sync(self):
        note = base64.b64encode("Meet by the station at 9 AM.".encode()).decode()
        return dict(accountId="local", account="Demo · Parcel", chats=[
            dict(id="sam", title="Sam", direct=True, messages=[
                dict(id="plan", text="這是明天的行程。", at=1798416200000, mine=False,
                     file=dict(name="明天的行程.txt", data=note)),
                dict(id="time", text="九點車站見！", at=1798416260000, mine=True,
                     replyTo="plan", delivery="delivered")])])

    def send_rich(self, *, accountId, chatId, requestId, text, replyTo=None, image=None, file=None):
        if accountId != "local" or chatId != "sam" or not (text.strip() or image or file):
            raise ValueError("Invalid request")
        return dict(accountId=accountId, chatId=chatId, requestId=requestId,
                    messageId="local-" + requestId, status="accepted")

    send_text = send_rich


if __name__ == "__main__":
    serve(Parcel())
