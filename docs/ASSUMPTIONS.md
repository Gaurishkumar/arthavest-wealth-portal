# Assumptions Register

The assignment sheet is nine one-line requirements. Everything below is **my assumption**, not a confirmed requirement.
"Confirm" marks the ones worth asking the internship team about.

| ID | Assumption | Reasoning | Confirm? |
|---|---|---|:--:|
| A-01 | Cloud is AWS | Chosen from "AWS/Azure" | |
| A-02 | Three staff roles exist: KycOfficer, SupportAgent, Admin. Customers self-register; staff are created by an Admin | Approval, support and user management need different people. Self-registration as staff would be a security hole | Yes |
| A-03 | "Customer issues" are support tickets raised in the same portal | The AI assistant needs a source of issues; email/phone channels are not mentioned | Yes |
| A-04 | Database is SQL Server | Not specified; the standard partner of .NET, available as RDS | |
| A-05 | Frontend is React + TypeScript | "Full stack" names no frontend; React with TypeScript is the common choice | |
| A-06 | Indian context: rupee amounts, PAN as tax ID, +91 mobile numbers | Incedo WM joiners in India | Yes |
| A-07 | Catalogue mixes banking and wealth products: savings, fixed deposit, SIP, managed portfolio, loan | Sheet says "banking products", department is Wealth Management. Figures are illustrative | Yes |
| A-08 | KYC documents belong to the customer and are reused across applications | Re-uploading the same PAN card for each product would be poor UX | Yes |
| A-09 | Each product lists its required document types; submission needs all uploaded, approval needs all verified | The smallest rule that gives KYC a purpose | Yes |
| A-10 | Eligibility is age, annual income and amount range only | Conservative; no invented credit scoring | Yes |
| A-11 | A customer may hold one open application per product | Prevents duplicates; a new one is allowed after a final status | Yes |
| A-12 | Approval is a single manual officer decision; the AI never decides applications | Automated credit decisions carry regulatory weight and were not requested | Yes |
| A-13 | Approval ends the workflow; no account number is opened | Core banking is not mentioned | |
| A-14 | Sensitive actions are audit-logged | Expected of any financial system | |
| A-15 | Admins cannot decide applications or read tickets | Separation of duties, least privilege | Yes |
| A-16 | Notifications are in-app and email. No SMS or push | "Receive notifications" names no channel | Yes |
| A-17 | Uploads: PDF, PNG or JPEG, at most 5 MB, one current file per document type | Common KYC limits | |
| A-18 | AI output is advisory. An agent reviews, edits and sends every reply | Sheet says the AI "helps support agents" | |
| A-19 | Personal identifiers are redacted before text reaches an AI model | Data minimisation | |
| A-20 | Without AWS credentials the assistant uses a deterministic local rule engine with the same output shape, always labelled as such in the UI | Lets the app run and be tested offline, and is the failure fallback | |
| A-21 | Next-best actions come from a fixed list of action types | Stops a model inventing actions the bank cannot perform | |
| A-22 | Risk appetite is self-declared (Conservative / Moderate / Aggressive) and informational | A real suitability questionnaire is a regulated artefact we should not invent | Yes |
| A-23 | Email verification and password reset are not in this version | Not requested; both need live email delivery. Listed as remaining work | Yes |
| A-24 | Data is not hard-deleted by users; replaced documents are kept as superseded | Audit needs; retention period must come from policy | Yes |
| A-26 | Eligibility is checked at submission and again at approval | A customer may change income in between | |
| A-25 | English only, light theme only | Not specified | |
