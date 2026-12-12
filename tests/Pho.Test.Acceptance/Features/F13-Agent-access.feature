Feature: F13 — Agent access
  AI agents connect to Pho's agent interface with no credentials and can do everything a person
  can do in the admin interface: author stubs and groups, step through history, verify received
  requests and back up the configuration. Agents and people share one configuration and one history.

  Scenario: An agent connects without credentials and is offered every operation
    Given these stubs:
      | name   | path    |
      | Charge | /charge |
    When an agent connects to Pho
    Then the agent is offered these operations:
      | operation                                  |
      | list the stub tree                         |
      | read a stub                                |
      | create a stub                              |
      | update a stub                              |
      | duplicate a stub                           |
      | enable or disable stubs                    |
      | delete stubs and groups                    |
      | move stubs and groups                      |
      | add a group                                |
      | read the configuration history             |
      | undo                                       |
      | redo                                       |
      | list received requests                     |
      | read a received request                    |
      | clear received requests                    |
      | export the configuration                   |
      | import a configuration                     |
      | format and validate a body                 |
      | build a Basic auth rule                    |
    And the agent can load the stub tree, a stub, a received request, the history and the export as context

  Scenario: A stub an agent creates is served and shown in the admin UI
    When an agent creates a stub "Ping" answering GET /ping with status 200 and body "pong"
    And a client sends GET /ping
    Then the request is answered by "Ping"
    When I open the stubs screen
    Then the stub tree shows "Ping"

  Scenario: Undo in the admin UI reverses an agent's change
    Given I note the configuration
    When an agent creates a stub "Ping" answering GET /ping with status 200 and body "pong"
    And I open the stubs screen
    And I undo
    Then the configuration is as I noted it

  Scenario: An agent undoes a change made in the admin UI, and redoes it
    Given I am on the stubs screen
    And I note the configuration
    When I create a stub "Ping" answering GET /ping
    And the agent undoes the latest change
    Then the configuration is as I noted it
    When the agent redoes the change
    Then a stub named "Ping" is stored

  Scenario: An agent's change is one entry in the shared history
    Given these groups:
      | name     | parent |
      | Payments |        |
    And these stubs:
      | name   | path    | group    |
      | Charge | /charge | Payments |
    When an agent disables the stub "Charge"
    Then the stub "Charge" is disabled
    And the history the agent reads ends with "Disabled stub 'Charge'" as the current position
    And undo is offered to the agent

  Scenario: An agent deletes a group with everything inside it in one undoable step
    Given these groups:
      | name     | parent |
      | Payments |        |
    And these stubs:
      | name   | path    | group    |
      | Charge | /charge | Payments |
    And I note the configuration
    When an agent deletes the group "Payments"
    Then no stub named "Charge" is stored
    When the agent undoes the latest change
    Then the configuration is as I noted it

  Scenario: An agent reads a received request in full
    When a client sends POST /orders?express=yes with body "{"sku":"A1"}" and these headers:
      | name         | value            |
      | Content-Type | application/json |
      | X-Trace      | abc-123          |
    And the agent reads the newest received request
    Then the agent sees method POST, path /orders and query "?express=yes"
    And the agent sees the header "X-Trace" with value "abc-123"
    And the agent sees the body "{"sku":"A1"}"
    And the agent sees that no stub matched

  Scenario Outline: Invalid input from an agent is refused with a reason and changes nothing
    Given I note the configuration
    When an agent <attempt>
    Then the agent is told "<reason>"
    And the configuration is as I noted it

    Examples:
      | attempt                                     | reason                                |
      | creates a stub with no path                 | Path is required.                     |
      | creates a stub with response status 42      | Response status must be a valid HTTP status code (100-599). |
      | duplicates a stub that does not exist       | does not exist.                       |
      | imports a file that is not JSON             | The file is not valid JSON.           |
      | adds a group inside a group that does not exist | does not exist.                   |

  Scenario: Agent traffic is not recorded as received requests
    When an agent connects to Pho
    And the agent lists the stub tree
    Then no received requests are recorded

  Scenario: The agent interface is served under the configured sub-path
    Given Pho is configured to be served under the sub-path "/Pho"
    When an agent connects to Pho under "/Pho"
    Then the agent is offered operations
