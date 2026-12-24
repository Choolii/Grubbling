// The part of a chat that is on screen: the conversation since the user last started a new one, or all of it when the user
// asked for the earlier messages. Pure, so the tests can check it.

export function visibleChat(data, showEarlier) {
  const mark = data.messages.findLastIndex(message => message.from === "mark");
  if (mark === -1) {
    return { ...data, hasEarlier: false, isNew: data.messages.length === 0 };
  }

  const isNew = mark === data.messages.length - 1;
  if (showEarlier) {
    return { ...data, hasEarlier: false, isNew };
  }

  const start = Date.parse(data.messages[mark].timeUtc);
  const isLater = card => Date.parse(card.createdUtc) >= start;
  return {
    ...data,
    messages: data.messages.slice(mark + 1),
    // A card that still waits for the user, or is being done, is shown whatever conversation it came from.
    suggestions: data.suggestions.filter(card => card.status === "open" || isLater(card)),
    changes: data.changes.filter(card => card.status === "pending" || (card.status === "approved" && !card.outcome) || isLater(card)),
    hasEarlier: true,
    isNew
  };
}
