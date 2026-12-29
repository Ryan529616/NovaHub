"""Offline fixture. No account, network, or real recipient."""
from hub_sdk import MessagingConnector, serve


class Postcard(MessagingConnector):
    def sync(self):
        return dict(accountId="postcard-local", account="Demo · Postcard", chats=[
            dict(id="sam", title="Sam", direct=True, messages=[
                dict(id="hello", at=1798414200000, mine=False, text="週末要不要去海邊騎車？")]),
            dict(id="river", title="River", direct=True, messages=[
                dict(id="hello", at=1798414800000, mine=False, text="明早八點在車站見。")])
        ])

    def send_text(self, *, accountId, chatId, requestId, text):
        if accountId != "postcard-local" or chatId not in {"sam", "river"} or not text.strip():
            raise ValueError("Wrong target")
        return dict(accountId=accountId, chatId=chatId, requestId=requestId,
                    messageId="local-" + requestId, status="accepted")


if __name__ == "__main__":
    serve(Postcard())
