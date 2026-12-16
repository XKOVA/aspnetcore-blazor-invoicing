// Each chapter names a focus target and explains the current task. No callbacks.
export const chapters = {
  login: [
    '[data-tour-id="login"]',
    'Follow One Invoice',
    'Create a draft as the requester, pay it from a different account and compare the receipt.',
    'Choose Sign In as Requester.',
  ],
  save: [
    '[data-tour-id="save"]',
    'Save the Line Items',
    'The draft is editable. Each saved revision has its own exact total.',
    'Keep the sample items or edit a line, then choose Save Draft.',
  ],
  issue: [
    '[data-tour-id="issue"]',
    'Issue the Saved Revision',
    'Issuing fixes the payer and total. To correct an item, edit the draft before issuing.',
    'Review the saved total and choose Issue Invoice.',
  ],
  payer: [
    '[data-tour-id="switch"]',
    'Change to the Named Payer',
    'Only the intended payer can approve this request. A requester can track it or cancel before approval.',
    'Choose Switch to Payer.',
  ],
  requester: [
    '[data-tour-id="switch"]',
    'Return to the Requester',
    'The requester owns the draft and can inspect the same saved outcome after payment.',
    'Choose Switch to Requester.',
  ],
  fund: [
    '[data-tour-id="fund"]',
    'Cover the Payer’s Balance',
    'This example starts with an empty wallet so you can see the funding requirement.',
    'Choose Fund Wallet and wait for a saved funding request.',
  ],
  funding: [
    '[data-tour-id="refresh"]',
    'Check the Deposit',
    'Funding must settle before the balance is available to pay.',
    'Choose Check Funding.',
  ],
  approve: [
    '[data-tour-id="approve"]',
    'Approve the Request',
    'Approval accepts this invoice. The payer still has to authorize and sign the payment.',
    'Verify the billed amount and choose Approve Request.',
  ],
  authorize: [
    '[data-tour-id="authorize"]',
    'Confirm the Payer',
    'A fresh sign-in confirms the payer for this exact payment.',
    'Choose Simulate Authorization.',
  ],
  sign: [
    '[data-tour-id="sign"]',
    'Sign the Payment',
    'The approved request now has a payment ready for a wallet signature.',
    'Check the total and choose Simulate Signing once.',
  ],
  check: [
    '[data-tour-id="refresh"]',
    'Check the Payment Outcome',
    'Read the existing payment until its status is final. A paid invoice has a receipt.',
    'Choose Check Status.',
  ],
  new: [
    '[data-tour-id="new"]',
    'Start a New Draft',
    'This request is closed. The previous revision remains unchanged.',
    'Choose New Invoice to make a new draft.',
  ],
  receipt: [
    '[data-tour-id="receipt"]',
    'Read the Confirmed Receipt',
    'The requester and payer can now read the same settled total.',
    'Open the receipt to verify the recorded result.',
  ],
  finish: [
    '[data-tour-id="close"]',
    'Verify the Outcome',
    'Inspect the confirmed details in this synthetic receipt. No real funds moved.',
    'Finish the tour, then close the receipt when you are ready.',
  ],
};
