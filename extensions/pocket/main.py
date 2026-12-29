"""Offline fixture. No account, network, or real recipient."""
from hub_sdk import MessagingConnector, serve


class Pocket(MessagingConnector):
    def sync(self):
        return dict(accountId="pocket-local", account="Demo · Pocket", chats=[
            dict(id="sam", title="Sam", direct=True, messages=[
                dict(id="hello", at=1798416000000, mine=False, text="我找到一間可以停單車的咖啡店！")]),
            dict(id="river", title="River", direct=True, messages=[
                dict(id="hello", at=1798414800000, mine=False, text="我會帶相機。")])
        ])

    def send_text(self, *, accountId, chatId, requestId, text):
        if accountId != "pocket-local" or chatId not in {"sam", "river"} or not text.strip():
            raise ValueError("Wrong target")
        return dict(accountId=accountId, chatId=chatId, requestId=requestId,
                    messageId="local-" + requestId, status="accepted")


if __name__ == "__main__":
    serve(Pocket())
